using System.IO;

namespace Opus4Net.Core;

public enum ReplacePolicy
{
    /// <summary>Ask before replacing (DOpus default).</summary>
    Ask,
    Always,
    Never,
    /// <summary>Replace only when the existing file is older than the one being copied.</summary>
    OlderOnly
}

public enum OverwriteChoice { Replace, ReplaceAll, Skip, SkipAll, Abort }
public enum ProtectedChoice { Delete, DeleteAll, Skip, Abort }

/// <summary>Questions the file engine asks while it works. Implementations marshal to the UI thread.</summary>
public interface IFileOpUi
{
    OverwriteChoice AskOverwrite(string source, string target);
    /// <summary>An entry failed. Return true to skip it and carry on, false to abort.</summary>
    bool AskContinueAfterError(string path, string message);
    ProtectedChoice AskDeleteProtected(string path);
    /// <summary>Yes/No question. Return true to go ahead.</summary>
    bool Confirm(string message);
    void Progress(string status, long done, long total);
}

public sealed class TransferItem
{
    public string SourcePath { get; init; } = "";
    public bool IsDirectory { get; init; }
    /// <summary>Name to give the copy in the destination (normally the source name).</summary>
    public string TargetName { get; init; } = "";
    /// <summary>Caller's object (the lister entry), handed back in the result.</summary>
    public object? Tag { get; init; }
}

public sealed class FileOpResult
{
    /// <summary>Items that were fully processed (and can be deselected).</summary>
    public List<object?> Completed { get; } = new();
    public int FilesDone { get; set; }
    public int Skipped { get; set; }
    public int Errors { get; set; }
    public bool Aborted { get; set; }
    /// <summary>Junctions and symbolic-link directories that were not followed.</summary>
    public List<string> SkippedLinks { get; } = new();
}

/// <summary>
/// Copy, move and delete with the safety checks DOpus users expect:
/// no operating on drive roots, no copying a directory into itself, a replace policy for
/// existing files, Abort between files, and no following of junctions inside trees.
/// Runs on a worker thread; all questions go through <see cref="IFileOpUi"/>.
/// </summary>
public sealed class FileOps
{
    private readonly IFileOpUi _ui;
    private readonly ReplacePolicy _policy;
    private readonly CancellationToken _ct;

    private bool _replaceAll;
    private bool _skipAll;
    private bool _deleteProtectedAll;
    private bool _abort;

    private long _bytesTotal;
    private long _bytesDone;

    public FileOps(IFileOpUi ui, ReplacePolicy policy, CancellationToken ct)
    {
        _ui = ui;
        _policy = policy;
        _ct = ct;
    }

    private bool Stopped => _abort || _ct.IsCancellationRequested;

    // ======================================================================
    //  Validation (call before starting, on the UI thread)
    // ======================================================================

    /// <summary>Returns a reason why this item cannot be transferred, or null if it is fine.</summary>
    public static string? ValidateTransfer(TransferItem item, string? destDir, bool move)
    {
        string verb = move ? "move" : "copy";
        if (string.IsNullOrWhiteSpace(destDir) || destDir.Equals("DRIVES:", StringComparison.OrdinalIgnoreCase))
            return "There is no destination directory.";
        if (PathSafety.IsDriveRoot(item.SourcePath))
            return $"Cannot {verb} a whole drive ({item.SourcePath}). Open it and select its contents instead.";
        if (!PathSafety.IsValidFileName(item.TargetName))
            return $"\"{item.TargetName}\" is not a valid name.";
        if (!Directory.Exists(destDir))
            return $"The destination {destDir} does not exist.";

        string target = Path.Combine(destDir, item.TargetName);
        if (PathSafety.PathsEqual(item.SourcePath, target))
            return move
                ? $"{item.TargetName} is already in {destDir}."
                : $"{item.TargetName}: source and destination are the same. Use Copy As or Clone to make a copy here.";
        if (item.IsDirectory && PathSafety.IsSameOrSubPath(destDir, item.SourcePath))
            return $"Cannot {verb} {item.TargetName} into itself.";
        return null;
    }

    // ======================================================================
    //  Copy / Move
    // ======================================================================

    public FileOpResult Transfer(IReadOnlyList<TransferItem> items, string destDir, bool move)
    {
        var result = new FileOpResult();

        // Byte count first so the bar means something and free space can be checked.
        _ui.Progress("Counting…", 0, 0);
        _bytesTotal = 0;
        foreach (var item in items)
        {
            if (Stopped) break;
            if (move && PathSafety.SameVolume(item.SourcePath, destDir)) continue; // a rename, no data moves
            _bytesTotal += item.IsDirectory ? DirectoryBytes(item.SourcePath) : FileBytes(item.SourcePath);
        }
        if (Stopped) { result.Aborted = true; return result; }

        long free = FreeSpace(destDir);
        if (free >= 0 && _bytesTotal > free &&
            !_ui.Confirm($"The selected entries need {Format(_bytesTotal)} but only {Format(free)} is free on the destination.\n\nCopy anyway?"))
        {
            result.Aborted = true;
            return result;
        }

        foreach (var item in items)
        {
            if (Stopped) break;
            string target = Path.Combine(destDir, item.TargetName);
            bool clean;
            try
            {
                if (move && PathSafety.SameVolume(item.SourcePath, destDir))
                    clean = item.IsDirectory ? MoveDirectorySameVolume(item.SourcePath, target, result)
                                             : TransferFile(item.SourcePath, target, move: true, result);
                else if (item.IsDirectory)
                {
                    clean = CopyDirectory(item.SourcePath, target, result);
                    if (move && clean && !Stopped) clean = DeleteTreeAfterMove(item.SourcePath, result);
                }
                else
                    clean = TransferFile(item.SourcePath, target, move, result);
            }
            catch (Exception ex)
            {
                clean = false;
                result.Errors++;
                if (!_ui.AskContinueAfterError(item.SourcePath, ex.Message)) _abort = true;
            }
            if (clean && !Stopped) result.Completed.Add(item.Tag);
        }

        result.Aborted = Stopped;
        return result;
    }

    /// <summary>Copies or moves one file. Returns true if the file ended up at the target.</summary>
    private bool TransferFile(string source, string target, bool move, FileOpResult result)
    {
        if (Stopped) return false;
        _ui.Progress(Path.GetFileName(source), _bytesDone, _bytesTotal);
        long size = FileBytes(source);

        try
        {
            if (Directory.Exists(target))
                throw new IOException($"A directory called {Path.GetFileName(target)} already exists in the destination.");

            if (File.Exists(target))
            {
                if (!ShouldReplace(source, target)) { result.Skipped++; return false; }
                ClearReadOnly(target);
            }

            if (move) File.Move(source, target, overwrite: true);
            else
            {
                File.Copy(source, target, overwrite: true);
                TryCopyTimes(source, target);
            }
            result.FilesDone++;
            _bytesDone += size;
            _ui.Progress(Path.GetFileName(source), _bytesDone, _bytesTotal);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.Errors++;
            if (!_ui.AskContinueAfterError(source, ex.Message)) _abort = true;
            return false;
        }
    }

    /// <summary>Recursive copy. Returns true only if every file was copied (nothing skipped or failed).</summary>
    private bool CopyDirectory(string sourceDir, string targetDir, FileOpResult result)
    {
        if (Stopped) return false;
        bool clean = true;

        if (File.Exists(targetDir))
        {
            result.Errors++;
            if (!_ui.AskContinueAfterError(sourceDir, $"A file called {Path.GetFileName(targetDir)} already exists in the destination."))
                _abort = true;
            return false;
        }

        try { Directory.CreateDirectory(targetDir); }
        catch (Exception ex)
        {
            result.Errors++;
            if (!_ui.AskContinueAfterError(sourceDir, ex.Message)) _abort = true;
            return false;
        }

        List<FileSystemInfo> children;
        try { children = new DirectoryInfo(sourceDir).EnumerateFileSystemInfos().ToList(); }
        catch (Exception ex)
        {
            result.Errors++;
            if (!_ui.AskContinueAfterError(sourceDir, ex.Message)) _abort = true;
            return false;
        }

        foreach (var child in children)
        {
            if (Stopped) return false;
            string childTarget = Path.Combine(targetDir, child.Name);
            if (child is DirectoryInfo d)
            {
                if (IsLink(d))
                {
                    result.SkippedLinks.Add(d.FullName);
                    clean = false;
                    continue;
                }
                clean &= CopyDirectory(d.FullName, childTarget, result);
            }
            else
            {
                clean &= TransferFile(child.FullName, childTarget, move: false, result);
            }
        }

        try { Directory.SetLastWriteTime(targetDir, Directory.GetLastWriteTime(sourceDir)); } catch { }
        return clean;
    }

    private bool MoveDirectorySameVolume(string source, string target, FileOpResult result)
    {
        if (!Directory.Exists(target) && !File.Exists(target))
        {
            _ui.Progress(Path.GetFileName(source), _bytesDone, _bytesTotal);
            try
            {
                Directory.Move(source, target);
                result.FilesDone++;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Errors++;
                if (!_ui.AskContinueAfterError(source, ex.Message)) _abort = true;
                return false;
            }
        }

        // Destination already has a directory of that name: merge file by file, then
        // remove the source only if everything made it across.
        bool clean = CopyDirectory(source, target, result);
        if (clean && !Stopped) clean = DeleteTreeAfterMove(source, result);
        return clean;
    }

    private bool DeleteTreeAfterMove(string dir, FileOpResult result)
    {
        try
        {
            DeleteTree(dir, askProtected: false);
            return true;
        }
        catch (Exception ex)
        {
            result.Errors++;
            if (!_ui.AskContinueAfterError(dir, "Copied, but the original could not be removed: " + ex.Message))
                _abort = true;
            return false;
        }
    }

    private bool ShouldReplace(string source, string target)
    {
        switch (_policy)
        {
            case ReplacePolicy.Always: return true;
            case ReplacePolicy.Never: return false;
            case ReplacePolicy.OlderOnly:
                return File.GetLastWriteTimeUtc(target) < File.GetLastWriteTimeUtc(source);
        }
        if (_replaceAll) return true;
        if (_skipAll) return false;
        switch (_ui.AskOverwrite(source, target))
        {
            case OverwriteChoice.Replace: return true;
            case OverwriteChoice.ReplaceAll: _replaceAll = true; return true;
            case OverwriteChoice.Skip: return false;
            case OverwriteChoice.SkipAll: _skipAll = true; return false;
            default: _abort = true; return false;
        }
    }

    // ======================================================================
    //  Delete
    // ======================================================================

    /// <summary>
    /// Deletes entries. With a <paramref name="recycle"/> callback, entries go to the Recycle Bin;
    /// otherwise they are removed permanently (protected files need confirmation).
    /// </summary>
    public FileOpResult Delete(IReadOnlyList<TransferItem> items, Action<string, bool>? recycle)
    {
        var result = new FileOpResult();
        int i = 0;
        foreach (var item in items)
        {
            if (Stopped) break;
            _ui.Progress(Path.GetFileName(item.SourcePath), i++, items.Count);

            if (PathSafety.IsDriveRoot(item.SourcePath))
            {
                result.Errors++;
                if (!_ui.AskContinueAfterError(item.SourcePath, "Refusing to delete a whole drive.")) _abort = true;
                continue;
            }

            try
            {
                bool done;
                if (recycle != null)
                {
                    recycle(item.SourcePath, item.IsDirectory);
                    done = true;
                }
                else if (item.IsDirectory)
                    done = DeleteTree(item.SourcePath, askProtected: true);
                else
                    done = DeleteFile(item.SourcePath, askProtected: true);

                if (done) { result.Completed.Add(item.Tag); result.FilesDone++; }
                else result.Skipped++;
            }
            catch (Exception ex)
            {
                result.Errors++;
                if (!_ui.AskContinueAfterError(item.SourcePath, ex.Message)) _abort = true;
            }
        }
        _ui.Progress("", items.Count, items.Count);
        result.Aborted = Stopped;
        return result;
    }

    /// <summary>Returns false if the user chose to skip a protected entry somewhere in the tree.</summary>
    private bool DeleteTree(string dir, bool askProtected)
    {
        var info = new DirectoryInfo(dir);
        if (IsLink(info))
        {
            // Remove the junction / link itself, never what it points at.
            info.Delete(false);
            return true;
        }

        bool all = true;
        foreach (var child in info.EnumerateFileSystemInfos().ToList())
        {
            if (Stopped) return false;
            if (child is DirectoryInfo d) all &= DeleteTree(d.FullName, askProtected);
            else all &= DeleteFile(child.FullName, askProtected);
        }
        if (!all || Stopped) return false;

        if ((info.Attributes & FileAttributes.ReadOnly) != 0)
            info.Attributes &= ~FileAttributes.ReadOnly;
        info.Delete(false);
        return true;
    }

    private bool DeleteFile(string path, bool askProtected)
    {
        var attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReadOnly) != 0)
        {
            if (askProtected && !_deleteProtectedAll)
            {
                switch (_ui.AskDeleteProtected(path))
                {
                    case ProtectedChoice.Delete: break;
                    case ProtectedChoice.DeleteAll: _deleteProtectedAll = true; break;
                    case ProtectedChoice.Skip: return false;
                    default: _abort = true; return false;
                }
            }
            File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
        File.Delete(path);
        return true;
    }

    // ======================================================================
    //  Helpers
    // ======================================================================

    public static bool IsLink(FileSystemInfo info)
        => (info.Attributes & FileAttributes.ReparsePoint) != 0;

    private static void ClearReadOnly(string path)
    {
        var a = File.GetAttributes(path);
        if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
    }

    private static void TryCopyTimes(string source, string target)
    {
        try { File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source)); } catch { }
    }

    private static long FileBytes(string path)
    {
        try { return new FileInfo(path).Length; } catch { return 0; }
    }

    /// <summary>Total size of the files in a tree, not following junctions. Stops on cancellation.</summary>
    public long DirectoryBytes(string dir)
    {
        long total = 0;
        var stack = new Stack<string>();
        stack.Push(dir);
        while (stack.Count > 0 && !Stopped)
        {
            string current = stack.Pop();
            try
            {
                foreach (var child in new DirectoryInfo(current).EnumerateFileSystemInfos())
                {
                    if (child is FileInfo f) total += f.Length;
                    else if (child is DirectoryInfo d && !IsLink(d)) stack.Push(d.FullName);
                }
            }
            catch { /* unreadable folder: count what we can */ }
        }
        return total;
    }

    /// <summary>Directory size for GetSizes, without a FileOps instance.</summary>
    public static long MeasureDirectory(string dir, CancellationToken ct)
    {
        var ops = new FileOps(NullUi.Instance, ReplacePolicy.Never, ct);
        return ops.DirectoryBytes(dir);
    }

    private static long FreeSpace(string dir)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(dir));
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return -1;
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch { return -1; }
    }

    public static string Format(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }

    private sealed class NullUi : IFileOpUi
    {
        public static readonly NullUi Instance = new();
        public OverwriteChoice AskOverwrite(string s, string t) => OverwriteChoice.Skip;
        public bool AskContinueAfterError(string p, string m) => true;
        public ProtectedChoice AskDeleteProtected(string p) => ProtectedChoice.Skip;
        public bool Confirm(string m) => false;
        public void Progress(string s, long d, long t) { }
    }
}
