using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.VisualBasic.FileIO;
using Opus4Net.Core;

namespace Opus4Net;

/// <summary>
/// Runs button functions. A function is a list of steps, one per line. Each step is either an
/// internal command (COPY, DELETE, RENAME, …, see <see cref="InternalVerbs"/>) or an external
/// program. Argument sequences ({s}, {f}, {RsTitle: Default}, …) are expanded by
/// <see cref="TokenExpander"/>; function flags (<see cref="FunctionFlags"/>) control how
/// external programs run.
/// </summary>
public class CommandEngine
{
    private readonly MainWindow _main;
    private bool _jobRunning;
    private string _lastSelectPattern = "#?";

    /// <summary>Longest command line passed to one process; longer {F} lists are split.</summary>
    private const int MaxCommandLine = 30000;

    public static readonly HashSet<string> InternalVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "COPY", "COPYAS", "MOVE", "MOVEAS", "CLONE", "DELETE", "MAKEDIR", "RENAME",
        "ALL", "SELECTALL", "NONE", "DESELECT", "TOGGLE", "INVERT", "SELECT",
        "PARENT", "ROOT", "DRIVES", "SCANDIR", "RESCAN", "REFRESH", "NEXTDRIVES",
        "READ", "HEXREAD", "SMARTREAD", "RUN",
        "SWAP", "SWAPWINDOW", "COPYWINDOW", "OTHERWINDOW",
        "GETSIZES", "REQUEST", "BEEP", "CONFIGURE", "ABORT", "STOP"
    };

    public CommandEngine(MainWindow main)
    {
        _main = main;
    }

    // =====================================================================
    //  Entry point
    // =====================================================================

    /// <summary>
    /// Runs a function. Steps are separated by newlines; with <paramref name="splitPipes"/>
    /// "||" also separates steps. A step that fails or is cancelled stops the rest.
    /// </summary>
    public async Task ExecuteAsync(string commands, FunctionFlags flags = FunctionFlags.None, bool splitPipes = false)
    {
        if (string.IsNullOrWhiteSpace(commands) || _jobRunning) return;

        var steps = commands.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .SelectMany(l => splitPipes ? l.Split("||") : new[] { l })
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("//"))
            .ToList();

        foreach (var step in steps)
        {
            if (!await RunStepAsync(step, flags)) break;
        }

        if (flags.HasFlag(FunctionFlags.RescanSource)) await _main.GetSourceLister().RefreshAsync();
        if (flags.HasFlag(FunctionFlags.RescanDestination)) await _main.GetDestinationLister().RefreshAsync();
    }

    private async Task<bool> RunStepAsync(string step, FunctionFlags flags)
    {
        var src = _main.GetSourceLister();
        var dst = _main.GetDestinationLister();
        var (verb, rest) = SplitVerb(step);

        if (!InternalVerbs.Contains(verb))
            return await RunExternalAsync(step, flags, src, dst);

        var selected = src.GetSelectedEntries().ToList();
        var ctx = MakeContext(src, dst, selected, flags);
        string? expanded = TokenExpander.Expand(rest, ctx);
        if (expanded == null) return false; // requester cancelled
        src.Deselect(Owners(ctx.Consumed));

        try
        {
            return await RunInternalAsync(verb.ToUpperInvariant(), SplitArgs(expanded), src, dst, selected);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
            return false;
        }
    }

    // =====================================================================
    //  Internal commands
    // =====================================================================

    private async Task<bool> RunInternalAsync(string verb, List<string> a, DopusLister src, DopusLister dst, List<FileSystemEntry> selected)
    {
        string? Arg(int i) => i < a.Count && a[i].Length > 0 ? a[i] : null;

        switch (verb)
        {
            case "COPY":
            case "MOVE":
                return await TransferAsync(src, dst, ItemsFor(src, selected, Arg(0)), Arg(1) ?? dst.CurrentPath, move: verb == "MOVE", renameTitle: null, fixedName: null);
            case "COPYAS":
            case "MOVEAS":
                return await TransferAsync(src, dst, ItemsFor(src, selected, Arg(0)), dst.CurrentPath, move: verb == "MOVEAS",
                                           renameTitle: verb == "COPYAS" ? "Copy As" : "Move As", fixedName: Arg(1));
            case "CLONE":
                return await TransferAsync(src, dst, ItemsFor(src, selected, Arg(0)), src.CurrentPath, move: false, renameTitle: "Clone", fixedName: Arg(1));
            case "DELETE":
                return await DeleteAsync(src, dst, ItemsFor(src, selected, Arg(0)), permanent: false);
            case "MAKEDIR":
                return await MakeDirAsync(src, Arg(0));
            case "RENAME":
                return await RenameAsync(src, ItemsFor(src, selected, Arg(0)), Arg(1));

            case "ALL":
            case "SELECTALL":
                src.SelectAll(true);
                return true;
            case "NONE":
            case "DESELECT":
                src.SelectAll(false);
                return true;
            case "TOGGLE":
            case "INVERT":
                src.InvertSelection();
                return true;
            case "SELECT":
                return SelectPattern(src, a);

            case "PARENT": await src.NavigateParentAsync(); return true;
            case "ROOT": await src.NavigateRootAsync(); return true;
            case "DRIVES": await src.ShowDrivesAsync(); return true;
            case "SCANDIR":
                return Arg(0) is { } dir && await src.LoadDirectoryAsync(dir);
            case "RESCAN":
            case "REFRESH":
                await src.RefreshAsync();
                await dst.RefreshAsync();
                await _main.RefreshDrivesAsync();
                return true;
            case "NEXTDRIVES":
                _main.NextDrivePage();
                return true;

            case "READ":
            case "HEXREAD":
            case "SMARTREAD":
            {
                var file = ItemsFor(src, selected, Arg(0)).FirstOrDefault(x => !x.IsDirectory);
                if (file == null) return true;
                file.IsSelected = false;
                TextViewer.Open(_main, file.FullPath,
                    verb == "HEXREAD" ? TextViewer.Mode.Hex : verb == "SMARTREAD" ? TextViewer.Mode.Smart : TextViewer.Mode.Text);
                return true;
            }
            case "RUN":
                foreach (var e in ItemsFor(src, selected, Arg(0)).Where(x => !x.IsDrive))
                {
                    e.IsSelected = false;
                    ShellOpen(e.FullPath, src.IsShowingDrives ? null : src.CurrentPath);
                }
                return true;

            case "SWAP":
            case "SWAPWINDOW":
                await _main.SwapPanesAsync();
                return true;
            case "COPYWINDOW":
                await dst.LoadDirectoryAsync(src.CurrentPath);
                return true;
            case "OTHERWINDOW":
                _main.ActivateOtherWindow();
                return true;

            case "GETSIZES":
                await GetSizesAsync(src, dst);
                return true;
            case "REQUEST":
                return ChoiceDialog.Show(_main, "WinOpus", string.Join(" ", a), "Okay", "Cancel") == 0;
            case "BEEP":
                System.Media.SystemSounds.Beep.Play();
                return true;
            case "CONFIGURE":
                _main.OpenConfigure();
                return true;
            case "ABORT":
            case "STOP":
                return false;
        }
        return true;
    }

    /// <summary>The named entry (from the source window, or any existing path), or the selection.</summary>
    private static List<FileSystemEntry> ItemsFor(DopusLister src, List<FileSystemEntry> selected, string? name)
    {
        if (name == null) return selected;
        var match = src.Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (match != null) return new List<FileSystemEntry> { match };

        string path = Path.IsPathRooted(name) || src.IsShowingDrives ? name : Path.Combine(src.CurrentPath, name);
        if (Directory.Exists(path))
            return new List<FileSystemEntry> { new() { Name = Path.GetFileName(path.TrimEnd('\\')), FullPath = Path.GetFullPath(path), IsDirectory = true } };
        if (File.Exists(path))
            return new List<FileSystemEntry> { new() { Name = Path.GetFileName(path), FullPath = Path.GetFullPath(path), Size = new FileInfo(path).Length } };
        throw new FileNotFoundException($"{name} not found.");
    }

    private static bool RefuseDrives(DopusLister src, IEnumerable<FileSystemEntry> items, string what)
    {
        if (!src.IsShowingDrives && !items.Any(e => e.IsDrive)) return false;
        MessageBox.Show(Application.Current.MainWindow,
            $"Drives can't be {what} from the DRIVES: list.\nOpen the drive and select its contents instead.",
            "WinOpus", MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    // ---------------- Copy / Move / Clone ----------------

    private async Task<bool> TransferAsync(DopusLister src, DopusLister dst, List<FileSystemEntry> entries, string? destDir,
                                           bool move, string? renameTitle, string? fixedName)
    {
        if (entries.Count == 0) return true;
        if (RefuseDrives(src, entries, move ? "moved" : "copied")) return false;

        // Collect new names first (Copy As / Move As / Clone), one requester per entry.
        var items = new List<TransferItem>();
        foreach (var e in entries)
        {
            string name = e.Name;
            if (renameTitle != null)
            {
                if (fixedName != null && entries.Count == 1) name = fixedName;
                else
                {
                    var dlg = new RenameDialog(renameTitle, e.Name, e.Name) { Owner = _main };
                    dlg.ShowDialog();
                    if (dlg.Result == RenameResult.Cancel) return false;
                    if (dlg.Result == RenameResult.Skip) continue;
                    name = dlg.ToPattern.Trim();
                }
            }
            items.Add(new TransferItem { SourcePath = e.FullPath, IsDirectory = e.IsDirectory, TargetName = name, Tag = e });
        }

        var problems = new List<string>();
        var valid = new List<TransferItem>();
        foreach (var item in items)
        {
            string? err = FileOps.ValidateTransfer(item, destDir, move);
            if (err == null) valid.Add(item); else problems.Add(err);
        }
        if (problems.Count > 0)
        {
            string list = string.Join("\n", problems.Take(8)) + (problems.Count > 8 ? $"\n… and {problems.Count - 8} more" : "");
            if (valid.Count == 0)
            {
                MessageBox.Show(_main, list, "WinOpus", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            if (ChoiceDialog.Show(_main, "WinOpus", list + $"\n\nContinue with the other {valid.Count} entr{(valid.Count == 1 ? "y" : "ies")}?", "Continue", "Cancel") != 0)
                return false;
        }
        if (valid.Count == 0) return true;

        string title = renameTitle ?? (move ? "Move" : "Copy");
        var result = await RunJobAsync(title, ops => ops.Transfer(valid, destDir!, move));

        src.Deselect(result.Completed.OfType<FileSystemEntry>());
        await src.RefreshAsync();
        if (!ReferenceEquals(dst, src)) await dst.RefreshAsync();
        ReportLinks(result);
        return !result.Aborted;
    }

    // ---------------- Delete ----------------

    /// <summary>Deletes the given entries. <paramref name="permanent"/> skips the Recycle Bin (Shift+Del).</summary>
    public async Task<bool> DeleteAsync(DopusLister src, DopusLister dst, List<FileSystemEntry> entries, bool permanent)
    {
        if (_jobRunning || entries.Count == 0) return true;
        if (RefuseDrives(src, entries, "deleted")) return false;

        var settings = _main.Settings;
        bool recycle = !permanent && settings.DeleteToRecycleBin;
        if (settings.ConfirmDelete || !recycle)
        {
            int dirs = entries.Count(e => e.IsDirectory), files = entries.Count - dirs;
            string what = $"{files} file{(files == 1 ? "" : "s")} and {dirs} director{(dirs == 1 ? "y" : "ies")}";
            string msg = recycle
                ? $"Move {what} to the Recycle Bin?"
                : $"Permanently delete {what}?\n\nThis cannot be undone.";
            if (ChoiceDialog.Show(_main, "Delete", msg, "Delete", "Cancel") != 0) return false;
        }

        var items = entries.Select(e => new TransferItem { SourcePath = e.FullPath, IsDirectory = e.IsDirectory, TargetName = e.Name, Tag = e }).ToList();
        var result = await RunJobAsync("Delete", ops => ops.Delete(items, recycle ? Recycle : null));

        src.Deselect(result.Completed.OfType<FileSystemEntry>());
        await src.RefreshAsync();
        if (string.Equals(dst.CurrentPath, src.CurrentPath, StringComparison.OrdinalIgnoreCase) && !ReferenceEquals(dst, src))
            await dst.RefreshAsync();
        return !result.Aborted;
    }

    private static void Recycle(string path, bool isDirectory)
    {
        if (isDirectory)
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        else
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }

    private async Task<FileOpResult> RunJobAsync(string title, Func<FileOps, FileOpResult> job)
    {
        var progress = new ProgressWindow(title) { Owner = _main };
        var ui = new DispatcherFileOpUi(_main, progress, title);
        var policy = _main.Settings.ReplacePolicy;
        _jobRunning = true;
        _main.SetBusy(true);
        progress.Show();
        try
        {
            return await Task.Run(() => job(new FileOps(ui, policy, progress.Token)));
        }
        finally
        {
            progress.Finish();
            _main.SetBusy(false);
            _jobRunning = false;
        }
    }

    private void ReportLinks(FileOpResult result)
    {
        if (result.SkippedLinks.Count == 0) return;
        string list = string.Join("\n", result.SkippedLinks.Take(10)) + (result.SkippedLinks.Count > 10 ? "\n…" : "");
        MessageBox.Show(_main,
            "These junctions / symbolic links were not followed, so the directories containing them " +
            $"were not completely copied and stay selected (a move left the originals in place):\n\n{list}",
            "WinOpus", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------------- MakeDir ----------------

    private async Task<bool> MakeDirAsync(DopusLister src, string? name)
    {
        if (src.IsShowingDrives)
        {
            Error("Open a drive or directory first.");
            return false;
        }
        name ??= InputDialog.Prompt(_main, "Enter the name of the directory to create:", "MakeDir");
        if (name == null) return false;
        name = name.Trim().Trim('"');
        if (!PathSafety.IsValidFileName(name))
        {
            Error($"\"{name}\" is not a valid directory name.");
            return false;
        }
        string path = Path.Combine(src.CurrentPath, name);
        if (Directory.Exists(path) || File.Exists(path))
        {
            Error($"{name} already exists.");
            return false;
        }
        Directory.CreateDirectory(path);
        await src.LoadDirectoryAsync(src.CurrentPath, new[] { name });
        return true;
    }

    // ---------------- Rename ----------------

    private async Task<bool> RenameAsync(DopusLister src, List<FileSystemEntry> entries, string? newName)
    {
        if (entries.Count == 0) return true;
        if (RefuseDrives(src, entries, "renamed")) return false;

        bool ok = true;
        if (newName != null && entries.Count == 1)
        {
            ok = TryRename(entries[0], newName);
        }
        else
        {
            var first = new RenameDialog("Rename", entries[0].Name, entries[0].Name, bulkHint: entries.Count > 1) { Owner = _main };
            first.ShowDialog();
            if (first.Result == RenameResult.Cancel) return false;

            string from = first.FromPattern.Trim(), to = first.ToPattern.Trim();
            if (first.Result == RenameResult.Ok && WildcardRename.IsPattern(from, to))
            {
                if (WildcardRename.Validate(from, to) is { } err)
                {
                    Error(err);
                    return false;
                }
                foreach (var e in entries)
                {
                    string? target = WildcardRename.Apply(e.Name, from, to);
                    if (target == null || target == e.Name) continue;
                    ok &= TryRename(e, target);
                }
            }
            else
            {
                // No *: a new name for each entry in turn (manual, Rename command).
                if (first.Result == RenameResult.Ok) ok &= TryRename(entries[0], to);
                for (int i = 1; i < entries.Count; i++)
                {
                    var dlg = new RenameDialog("Rename", entries[i].Name, entries[i].Name) { Owner = _main };
                    dlg.ShowDialog();
                    if (dlg.Result == RenameResult.Cancel) break;
                    if (dlg.Result == RenameResult.Skip) continue;
                    ok &= TryRename(entries[i], dlg.ToPattern.Trim());
                }
            }
        }
        await src.RefreshAsync();
        return ok;
    }

    private bool TryRename(FileSystemEntry e, string newName)
    {
        newName = newName.Trim();
        if (newName == e.Name) { e.IsSelected = false; return true; }
        if (!PathSafety.IsValidFileName(newName))
        {
            Error($"\"{newName}\" is not a valid name.");
            return false;
        }
        string parent = Path.GetDirectoryName(e.FullPath)!;
        string target = Path.Combine(parent, newName);
        bool caseOnly = string.Equals(newName, e.Name, StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!caseOnly && (File.Exists(target) || Directory.Exists(target)))
                throw new IOException($"{newName} already exists.");

            if (caseOnly)
            {
                // Windows won't always rename "foo" to "Foo" directly; go via a temporary name.
                string temp = Path.Combine(parent, $"~winopus{Guid.NewGuid():N}");
                Move(e, e.FullPath, temp);
                Move(e, temp, target);
            }
            else Move(e, e.FullPath, target);
            e.IsSelected = false;
            return true;
        }
        catch (Exception ex)
        {
            Error($"Could not rename {e.Name}:\n{ex.Message}");
            return false;
        }

        static void Move(FileSystemEntry e, string from, string to)
        {
            if (e.IsDirectory) Directory.Move(from, to);
            else File.Move(from, to);
        }
    }

    // ---------------- Select / GetSizes ----------------

    private bool SelectPattern(DopusLister src, List<string> a)
    {
        bool onlyFiles = a.Any(x => x.Equals("ONLYFILES", StringComparison.OrdinalIgnoreCase));
        bool onlyDirs = a.Any(x => x.Equals("ONLYDIRS", StringComparison.OrdinalIgnoreCase));
        string? pattern = a.FirstOrDefault(x => !x.Equals("ONLYFILES", StringComparison.OrdinalIgnoreCase)
                                             && !x.Equals("ONLYDIRS", StringComparison.OrdinalIgnoreCase)
                                             && !x.Equals("NAME", StringComparison.OrdinalIgnoreCase));
        pattern ??= InputDialog.Prompt(_main,
            "Select entries matching (AmigaDOS wildcards: #?  ?  (a|b)  [a-z]  ~):", "Select", _lastSelectPattern);
        if (pattern == null) return false;
        _lastSelectPattern = pattern;
        src.SelectByPattern(pattern, onlyFiles, onlyDirs);
        return true;
    }

    private async Task GetSizesAsync(DopusLister src, DopusLister dst)
    {
        var dirs = src.GetSelectedEntries().Where(e => e.IsDirectory && !e.IsDrive && !e.SizeKnown).ToList();
        if (dirs.Count > 0)
        {
            var progress = new ProgressWindow("GetSizes") { Owner = _main };
            _jobRunning = true;
            _main.SetBusy(true);
            progress.Show();
            try
            {
                int i = 0;
                foreach (var d in dirs)
                {
                    if (progress.Token.IsCancellationRequested) break;
                    progress.Report(d.Name, i++, dirs.Count);
                    long size = await Task.Run(() => FileOps.MeasureDirectory(d.FullPath, progress.Token));
                    if (progress.Token.IsCancellationRequested) break;
                    d.Size = size;
                    d.SizeKnown = true;
                }
            }
            finally
            {
                progress.Finish();
                _main.SetBusy(false);
                _jobRunning = false;
            }
        }

        // DOpus appends Y/N: would the selection fit in the other window's free space?
        long selected = src.GetSelectedEntries().Sum(e => e.IsDirectory ? (e.SizeKnown ? e.Size : 0) : e.Size);
        src.SetStatsSuffix(dst.FreeSpace >= 0 ? (selected <= dst.FreeSpace ? "  fits: Y" : "  fits: N") : "");
    }

    // =====================================================================
    //  External programs
    // =====================================================================

    private async Task<bool> RunExternalAsync(string step, FunctionFlags flags, DopusLister src, DopusLister dst)
    {
        var prepared = TokenExpander.Prepare(step, MakeContext(src, dst, src.GetSelectedEntries().ToList(), flags));
        if (prepared == null) return false; // requester cancelled
        string? workDir = WorkingDirectory(flags, src, dst);

        if (flags.HasFlag(FunctionFlags.DoAllFiles) && TokenExpander.UsesFirstEntryToken(step))
        {
            // "Do all files": run once per selected entry, each taking its turn as {f} / {o}.
            var done = new HashSet<FileSystemEntry>();
            while (true)
            {
                var remaining = src.GetSelectedEntries().Where(e => !done.Contains(e)).ToList();
                if (remaining.Count == 0) break;
                var ctx = MakeContext(src, dst, remaining, flags);
                string line = prepared.Expand(ctx);
                done.Add(remaining[0]);
                foreach (var e in Owners(ctx.Consumed)) done.Add(e);
                if (!await LaunchAsync(line, flags, workDir)) return false;
                src.Deselect(Owners(ctx.Consumed));
            }
            return true;
        }

        // One run, or several if a {F} list makes the command line too long (manual §4.1).
        var pending = src.GetSelectedEntries().ToList();
        bool usesAll = TokenExpander.UsesAllEntriesToken(step);
        do
        {
            int take = pending.Count;
            TokenContext ctx;
            string line;
            while (true)
            {
                ctx = MakeContext(src, dst, pending.Take(Math.Max(take, 0)).ToList(), flags);
                line = prepared.Expand(ctx);
                if (!usesAll || line.Length <= MaxCommandLine || take <= 1) break;
                take /= 2;
            }
            if (!await LaunchAsync(line, flags, workDir)) return false;
            var used = Owners(ctx.Consumed).ToList();
            src.Deselect(used);
            if (!usesAll) break;
            pending = pending.Skip(Math.Max(take, 1)).ToList();
        } while (pending.Count > 0);
        return true;
    }

    private static string? WorkingDirectory(FunctionFlags flags, DopusLister src, DopusLister dst)
    {
        if (flags.HasFlag(FunctionFlags.CdDestination) && !dst.IsShowingDrives && Directory.Exists(dst.CurrentPath))
            return dst.CurrentPath;
        if (!src.IsShowingDrives && Directory.Exists(src.CurrentPath))
            return src.CurrentPath;
        return null;
    }

    private async Task<bool> LaunchAsync(string commandLine, FunctionFlags flags, string? workDir)
    {
        commandLine = commandLine.Trim();
        if (commandLine.Length == 0) return true;
        var (program, arguments) = SplitProgram(commandLine);

        try
        {
            if (flags.HasFlag(FunctionFlags.OutputToFile))
            {
                // Run through cmd so built-ins (dir, type) and redirection work; show the output.
                var psi = new ProcessStartInfo("cmd.exe", $"/d /s /c \"chcp 65001>nul & {commandLine}\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                if (workDir != null) psi.WorkingDirectory = workDir;
                using var p = Process.Start(psi)!;
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                await p.WaitForExitAsync();
                string text = await stdout;
                string err = await stderr;
                if (err.Length > 0) text += (text.Length > 0 ? "\n" : "") + err;
                TextViewer.Show(_main, $"Output — {commandLine}", text.Length == 0 ? $"(no output, exit code {p.ExitCode})" : text);
                return true;
            }

            ProcessStartInfo start = flags.HasFlag(FunctionFlags.OutputWindow)
                ? new ProcessStartInfo("cmd.exe", $"/d /s /c \"{commandLine} & echo. & pause\"") { UseShellExecute = true }
                : new ProcessStartInfo(program, arguments) { UseShellExecute = true };
            if (workDir != null) start.WorkingDirectory = workDir;

            using var proc = Process.Start(start);
            if (proc != null && !flags.HasFlag(FunctionFlags.RunAsync))
                await proc.WaitForExitAsync();
            return true;
        }
        catch (Exception ex)
        {
            Error($"Could not start '{program}':\n{ex.Message}");
            return false;
        }
    }

    private void ShellOpen(string path, string? workDir)
    {
        try
        {
            var psi = new ProcessStartInfo(path) { UseShellExecute = true };
            if (workDir != null) psi.WorkingDirectory = workDir;
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex)
        {
            Error($"Could not open {Path.GetFileName(path)}:\n{ex.Message}");
        }
    }

    // =====================================================================
    //  Helpers
    // =====================================================================

    private TokenContext MakeContext(DopusLister src, DopusLister dst, IReadOnlyList<FileSystemEntry> selected, FunctionFlags flags)
        => new()
        {
            SourcePath = src.IsShowingDrives ? "" : src.CurrentPath,
            DestPath = dst.IsShowingDrives ? "" : dst.CurrentPath,
            Selected = selected.Select(e => new TokenEntry
            {
                Name = e.Name,
                FullPath = e.FullPath,
                IsDirectory = e.IsDirectory,
                Size = e.Size,
                Owner = e
            }).ToList(),
            Quote = !flags.HasFlag(FunctionFlags.NoFilenameQuote),
            RecursiveDirs = flags.HasFlag(FunctionFlags.RecursiveDirs),
            Requester = (kind, title, def) => Requesters.Show(_main, kind, title, def)
        };

    private static IEnumerable<FileSystemEntry> Owners(IEnumerable<TokenEntry> tokens)
        => tokens.Select(t => t.Owner).OfType<FileSystemEntry>();

    /// <summary>First word (the verb) and the rest of the step.</summary>
    private static (string Verb, string Remainder) SplitVerb(string step)
    {
        step = step.Trim();
        if (step.StartsWith('"')) return ("", step); // a quoted program path is never an internal verb
        int sp = step.IndexOfAny(new[] { ' ', '\t' });
        return sp < 0 ? (step, "") : (step[..sp], step[(sp + 1)..].Trim());
    }

    /// <summary>Program and arguments of a command line, honouring a quoted program path.</summary>
    public static (string Program, string Arguments) SplitProgram(string commandLine)
    {
        commandLine = commandLine.Trim();
        if (commandLine.StartsWith('"'))
        {
            int end = commandLine.IndexOf('"', 1);
            if (end < 0) return (commandLine.Trim('"'), "");
            return (commandLine[1..end], commandLine[(end + 1)..].Trim());
        }
        int sp = commandLine.IndexOf(' ');
        return sp < 0 ? (commandLine, "") : (commandLine[..sp], commandLine[(sp + 1)..].Trim());
    }

    /// <summary>Splits internal-command arguments on spaces, keeping "quoted strings" together.</summary>
    public static List<string> SplitArgs(string s)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false, any = false;
        foreach (char c in s)
        {
            if (c == '"') { inQuotes = !inQuotes; any = true; continue; }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (any) { list.Add(sb.ToString()); sb.Clear(); any = false; }
                continue;
            }
            sb.Append(c);
            any = true;
        }
        if (any) list.Add(sb.ToString());
        return list;
    }

    private void Error(string message)
        => MessageBox.Show(_main, message, "WinOpus", MessageBoxButton.OK, MessageBoxImage.Warning);
}
