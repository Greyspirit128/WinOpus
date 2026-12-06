using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace Opus4Net;

public class CommandEngine
{
    private readonly MainWindow _main;

    public CommandEngine(MainWindow main)
    {
        _main = main;
    }

    /// <summary>
    /// Execute a command string. Supports multi-line sequences:
    /// each non-empty line is run in order. Lines starting with // are comments.
    /// </summary>
    public async Task ExecuteAsync(string rawCommand)
    {
        if (string.IsNullOrWhiteSpace(rawCommand)) return;

        // Split into sequence steps (newline or "||" separated)
        var steps = rawCommand
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split(new[] { '\n' }, StringSplitOptions.None)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("//"))
            .ToList();

        // Also support classic "||" separator on a single line
        if (steps.Count == 1 && steps[0].Contains("||"))
        {
            steps = steps[0]
                .Split(new[] { "||" }, StringSplitOptions.None)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
        }

        foreach (var step in steps)
        {
            bool continueSequence = await ExecuteSingleAsync(step);
            if (!continueSequence) break;
        }
    }

    private async Task<bool> ExecuteSingleAsync(string rawCommand)
    {
        var src = _main.GetSourceLister();
        var dst = _main.GetDestinationLister();
        if (src == null) return false;

        string? cmd = rawCommand.Trim();

        // Interactive prompt tokens first
        cmd = ExpandPromptTokens(cmd);
        if (cmd == null) return false; // user cancelled → abort sequence

        // Path / file tokens
        string srcPath = src.CurrentPath;
        string dstPath = dst?.CurrentPath ?? string.Empty;
        string parentPath = srcPath == "DRIVES:"
            ? srcPath
            : (Directory.GetParent(srcPath)?.FullName ?? srcPath);

        var selectedItems = src.GetSelectedEntries().ToList();
        int selectedCount = selectedItems.Count;

        cmd = cmd.Replace("{s}", srcPath)
                 .Replace("{d}", dstPath)
                 .Replace("{p}", parentPath)
                 .Replace("{n}", selectedCount.ToString())
                 .Replace("{date}", DateTime.Now.ToString("yyyy-MM-dd"))
                 .Replace("{time}", DateTime.Now.ToString("HH:mm:ss"))
                 .Replace("{datetime}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

        // Environment variables: {env:VARNAME}
        cmd = Regex.Replace(cmd, @"\{env:([^}]+)\}", m =>
        {
            string? val = Environment.GetEnvironmentVariable(m.Groups[1].Value.Trim());
            return val ?? "";
        });

        // File tokens
        cmd = ExpandFileTokens(cmd, selectedItems);

        // Parse verb + args
        string[] parts = SplitCommandLine(cmd);
        string verb = parts.Length > 0 ? parts[0].ToUpperInvariant() : "";
        string args = parts.Length > 1 ? parts[1] : string.Empty;

        try
        {
            switch (verb)
            {
                case "COPY":
                    await CopyItemsAsync(selectedItems, dst?.CurrentPath, move: false);
                    break;
                case "COPYAS":
                    await CopyAsItemsAsync(selectedItems, dst?.CurrentPath, move: false);
                    break;
                case "MOVE":
                    await CopyItemsAsync(selectedItems, dst?.CurrentPath, move: true);
                    break;
                case "MOVEAS":
                    await CopyAsItemsAsync(selectedItems, dst?.CurrentPath, move: true);
                    break;
                case "DELETE":
                    await DeleteItemsAsync(selectedItems);
                    break;
                case "MAKEDIR":
                    CreateDirectory(src.CurrentPath, args);
                    break;
                case "RENAME":
                    RenameSelected(selectedItems);
                    break;
                case "SELECTALL":
                case "ALL":
                    src.SelectAll(true);
                    break;
                case "NONE":
                case "DESELECT":
                    src.SelectAll(false);
                    break;
                case "INVERT":
                    src.InvertSelection();
                    break;
                case "PARENT":
                    src.NavigateParent();
                    break;
                case "ROOT":
                    src.NavigateRoot();
                    break;
                case "DRIVES":
                    src.ShowDrives();
                    break;
                case "RESCAN":
                case "REFRESH":
                    src.RefreshDirectory();
                    dst?.RefreshDirectory();
                    src.RefreshDriveStrip();
                    dst?.RefreshDriveStrip();
                    _main.RefreshDriveList();
                    _main.RenderDriveColumnPublic();
                    break;
                case "READ":
                case "HEXREAD":
                    if (selectedItems.FirstOrDefault(x => !x.IsDirectory) is { } file)
                        _main.OpenInternalViewer(file.FullPath, hexMode: verb == "HEXREAD");
                    break;
                case "SWAP":
                    _main.SwapPanes();
                    break;
                case "ABORT":
                case "STOP":
                    return false; // stop sequence
                default:
                    LaunchExternal(cmd, selectedItems);
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "WinOpus Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            if (verb is "COPY" or "COPYAS" or "MOVE" or "MOVEAS" or "DELETE" or "MAKEDIR" or "RENAME")
            {
                // Always refresh both panes on UI thread after mutating ops
                src.RefreshDirectory();
                dst?.RefreshDirectory();
            }
        }

        return true;
    }

    private string? ExpandPromptTokens(string cmd)
    {
        var matches = Regex.Matches(cmd, @"\{R([spf])""([^""]*)""\}");
        foreach (Match m in matches)
        {
            string kind = m.Groups[1].Value;
            string promptText = m.Groups[2].Value;
            string title = kind switch
            {
                "p" => "Select Path",
                "f" => "Enter Filename",
                _ => "WinOpus Request"
            };
            string? input = InputDialog.Prompt(_main, promptText, title);
            if (input == null) return null;
            cmd = cmd.Replace(m.Value, input);
        }
        return cmd;
    }

    private static string ExpandFileTokens(string input, List<FileSystemEntry> selected)
    {
        if (selected.Count == 0)
        {
            return input.Replace("{f}", "")
                        .Replace("{F}", "")
                        .Replace("{o}", "")
                        .Replace("{O}", "")
                        .Replace("{ext}", "")
                        .Replace("{size}", "");
        }

        var first = selected[0];
        string firstFull = $"\"{first.FullPath}\"";
        string allFull = string.Join(" ", selected.Select(s => $"\"{s.FullPath}\""));
        string firstName = $"\"{first.Name}\"";
        string allNames = string.Join(" ", selected.Select(s => $"\"{s.Name}\""));
        string ext = first.IsDirectory ? "" : (Path.GetExtension(first.Name) ?? "");
        string size = first.IsDirectory ? "0" : first.Size.ToString();

        // Unquoted variants
        string firstFullU = first.FullPath;
        string firstNameU = first.Name;

        return input.Replace("{f}", firstFull)
                    .Replace("{F}", allFull)
                    .Replace("{o}", firstName)
                    .Replace("{O}", allNames)
                    .Replace("{fu}", firstFullU)   // unquoted full
                    .Replace("{ou}", firstNameU)   // unquoted name
                    .Replace("{ext}", ext)
                    .Replace("{size}", size);
    }

    /// <summary>Split into verb + remainder, respecting quotes.</summary>
    private static string[] SplitCommandLine(string cmd)
    {
        cmd = cmd.Trim();
        if (string.IsNullOrEmpty(cmd)) return Array.Empty<string>();

        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            if (end > 0)
            {
                string first = cmd[1..end];
                string rest = cmd[(end + 1)..].Trim();
                return string.IsNullOrEmpty(rest) ? new[] { first } : new[] { first, rest };
            }
        }

        var parts = cmd.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts;
    }

    private void LaunchExternal(string fullCmd, List<FileSystemEntry> selected)
    {
        fullCmd = ExpandFileTokens(fullCmd, selected);
        fullCmd = fullCmd.Trim();

        string fileName;
        string arguments;

        if (fullCmd.StartsWith('"'))
        {
            int end = fullCmd.IndexOf('"', 1);
            if (end < 0)
            {
                fileName = fullCmd.Trim('"');
                arguments = "";
            }
            else
            {
                fileName = fullCmd[1..end];
                arguments = fullCmd[(end + 1)..].Trim();
            }
        }
        else
        {
            var parts = fullCmd.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            fileName = parts[0];
            arguments = parts.Length > 1 ? parts[1] : "";
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not start '{fileName}':\n{ex.Message}", "WinOpus",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task CopyItemsAsync(List<FileSystemEntry> items, string? destFolder, bool move)
    {
        if (string.IsNullOrEmpty(destFolder) || items.Count == 0) return;
        if (destFolder == "DRIVES:") return;

        var progress = new ProgressWindow(move ? "Moving..." : "Copying...") { Owner = _main };
        progress.Show();

        int total = items.Count;
        int done = 0;

        try
        {
            await Task.Run(() =>
            {
                foreach (var item in items)
                {
                    progress.Dispatcher.Invoke(() =>
                    {
                        progress.SetStatus($"{(move ? "Moving" : "Copying")}: {item.Name}");
                        progress.SetProgress(done, total);
                    });

                    string destPath = Path.Combine(destFolder, item.Name);
                    try
                    {
                        if (item.IsDirectory)
                        {
                            CopyDirectoryRecursive(item.FullPath, destPath);
                            if (move) Directory.Delete(item.FullPath, true);
                        }
                        else
                        {
                            if (move)
                                File.Move(item.FullPath, destPath, overwrite: true);
                            else
                                File.Copy(item.FullPath, destPath, overwrite: true);
                        }
                    }
                    catch (Exception ex)
                    {
                        progress.Dispatcher.Invoke(() =>
                            MessageBox.Show($"Failed on {item.Name}:\n{ex.Message}", "WinOpus",
                                MessageBoxButton.OK, MessageBoxImage.Warning));
                    }
                    done++;
                }
            });
        }
        finally
        {
            progress.Close();
            // Ensure listers show new files immediately
            _main.Dispatcher.Invoke(() =>
            {
                _main.GetSourceLister().RefreshDirectory();
                _main.GetDestinationLister().RefreshDirectory();
            });
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
        foreach (var dir in Directory.GetDirectories(sourceDir))
            CopyDirectoryRecursive(dir, Path.Combine(destDir, Path.GetFileName(dir)));
    }

    private async Task DeleteItemsAsync(List<FileSystemEntry> items)
    {
        if (items.Count == 0) return;
        var res = MessageBox.Show(
            $"Delete {items.Count} selected item(s)?\n\nThis cannot be undone.",
            "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res != MessageBoxResult.Yes) return;

        var progress = new ProgressWindow("Deleting...") { Owner = _main };
        progress.Show();

        int total = items.Count;
        int done = 0;

        try
        {
            await Task.Run(() =>
            {
                foreach (var item in items)
                {
                    progress.Dispatcher.Invoke(() =>
                    {
                        progress.SetStatus($"Deleting: {item.Name}");
                        progress.SetProgress(done, total);
                    });
                    try
                    {
                        if (item.IsDirectory)
                            Directory.Delete(item.FullPath, true);
                        else
                            File.Delete(item.FullPath);
                    }
                    catch (Exception ex)
                    {
                        progress.Dispatcher.Invoke(() =>
                            MessageBox.Show($"Failed to delete {item.Name}:\n{ex.Message}", "WinOpus",
                                MessageBoxButton.OK, MessageBoxImage.Warning));
                    }
                    done++;
                }
            });
        }
        finally
        {
            progress.Close();
        }
    }

    private static void CreateDirectory(string basePath, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || basePath == "DRIVES:") return;
        Directory.CreateDirectory(Path.Combine(basePath, name.Trim('"')));
    }

    private void RenameSelected(List<FileSystemEntry> items)
    {
        if (items.Count == 0) return;

        // First dialog: pattern mode (manual-style From / As with * wildcards)
        var first = new RenameDialog("Rename", items[0].Name, items[0].Name, bulkHint: items.Count > 1) { Owner = _main };
        if (first.ShowDialog() != true || first.Result != RenameResult.Ok) return;

        string fromPat = first.FromPattern;
        string toPat = first.ToPattern;
        bool patternMode = fromPat.Contains('*') || toPat.Contains('*');

        if (patternMode)
        {
            foreach (var item in items)
            {
                string? newName = ApplyWildcardRename(item.Name, fromPat, toPat);
                if (string.IsNullOrWhiteSpace(newName) || newName == item.Name) continue;
                try { DoRename(item, newName); }
                catch (Exception ex)
                {
                    MessageBox.Show($"Could not rename {item.Name}:\n{ex.Message}", "WinOpus");
                }
            }
            return;
        }

        // Non-pattern: first item uses the dialog result, rest get their own dialogs
        try { DoRename(items[0], toPat); }
        catch (Exception ex) { MessageBox.Show($"Could not rename {items[0].Name}:\n{ex.Message}", "WinOpus"); }

        for (int i = 1; i < items.Count; i++)
        {
            var item = items[i];
            var dlg = new RenameDialog("Rename", item.Name, item.Name) { Owner = _main };
            if (dlg.ShowDialog() != true) break;
            if (dlg.Result == RenameResult.Cancel) break;
            if (dlg.Result == RenameResult.Skip) continue;
            try { DoRename(item, dlg.ToPattern); }
            catch (Exception ex) { MessageBox.Show($"Could not rename {item.Name}:\n{ex.Message}", "WinOpus"); }
        }
    }

    private static void DoRename(FileSystemEntry item, string newName)
    {
        newName = newName.Trim();
        if (string.IsNullOrWhiteSpace(newName) || newName.Contains('*')) return;
        string parent = Path.GetDirectoryName(item.FullPath)!;
        string newPath = Path.Combine(parent, newName);
        if (item.IsDirectory) Directory.Move(item.FullPath, newPath);
        else File.Move(item.FullPath, newPath);
    }

    /// <summary>
    /// Classic Opus-style single-star rename:
    ///  - from without *: treat to as template with * = original name (prefix/suffix)
    ///  - from with * and to with *: replace matched segment
    /// </summary>
    private static string? ApplyWildcardRename(string name, string fromPat, string toPat)
    {
        if (!fromPat.Contains('*') && toPat.Contains('*'))
        {
            // *.pic or A* style against full name
            return toPat.Replace("*", name);
        }
        if (fromPat.Contains('*') && toPat.Contains('*'))
        {
            int fs = fromPat.IndexOf('*');
            string fPre = fromPat[..fs];
            string fSuf = fromPat[(fs + 1)..];
            if (!name.StartsWith(fPre, StringComparison.OrdinalIgnoreCase)) return null;
            if (!name.EndsWith(fSuf, StringComparison.OrdinalIgnoreCase)) return null;
            if (name.Length < fPre.Length + fSuf.Length) return null;
            string mid = name.Substring(fPre.Length, name.Length - fPre.Length - fSuf.Length);
            int ts = toPat.IndexOf('*');
            return toPat[..ts] + mid + toPat[(ts + 1)..];
        }
        // no wildcards in pattern mode fallback
        return toPat;
    }

    private async Task CopyAsItemsAsync(List<FileSystemEntry> items, string? destDir, bool move)
    {
        if (items.Count == 0) return;
        if (string.IsNullOrWhiteSpace(destDir) || destDir == "DRIVES:")
        {
            MessageBox.Show("No valid destination directory.", "WinOpus");
            return;
        }

        foreach (var item in items)
        {
            var dlg = new RenameDialog(move ? "Move As" : "Copy As", item.Name, item.Name) { Owner = _main };
            if (dlg.ShowDialog() != true) break;
            if (dlg.Result == RenameResult.Cancel) break;
            if (dlg.Result == RenameResult.Skip) continue;

            string newName = dlg.ToPattern.Trim();
            if (string.IsNullOrWhiteSpace(newName) || newName.Contains('*')) continue;
            string destPath = Path.Combine(destDir, newName);
            try
            {
                if (item.IsDirectory)
                {
                    if (move) Directory.Move(item.FullPath, destPath);
                    else await Task.Run(() => CopyDirectoryRecursive(item.FullPath, destPath));
                }
                else
                {
                    if (move) File.Move(item.FullPath, destPath, overwrite: false);
                    else File.Copy(item.FullPath, destPath, overwrite: false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed on {item.Name}:\n{ex.Message}", "WinOpus");
            }
        }
    
        _main.GetSourceLister().RefreshDirectory();
        _main.GetDestinationLister().RefreshDirectory();
    }

}

