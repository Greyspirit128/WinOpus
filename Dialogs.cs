using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Opus4Net.Core;

namespace Opus4Net;

/// <summary>
/// A DOpus-style requester: a message and a row of buttons. Returns the index of the
/// button pressed, or -1 if the window was closed.
/// </summary>
public static class ChoiceDialog
{
    public static int Show(Window? owner, string title, string message, params string[] buttons)
    {
        int result = -1;
        var win = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 360,
            MaxWidth = 720,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Background = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
            FontFamily = new FontFamily("Consolas"),
            ShowInTaskbar = false
        };
        if (owner != null && owner.IsLoaded) win.Owner = owner;

        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button
            {
                Content = buttons[i],
                MinWidth = 84,
                Height = 28,
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(8, 2, 8, 2),
                IsDefault = i == 0
            };
            if (Application.Current.TryFindResource("OpusButton") is Style st) b.Style = st;
            b.Click += (_, _) => { result = index; win.Close(); };
            row.Children.Add(b);
        }
        panel.Children.Add(row);
        win.Content = new Border
        {
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            Margin = new Thickness(4),
            Child = panel
        };
        win.ShowDialog();
        return result;
    }
}

/// <summary>Answers <see cref="FileOps"/> questions on the UI thread and drives the progress window.</summary>
public sealed class DispatcherFileOpUi : IFileOpUi
{
    private readonly Window _owner;
    private readonly ProgressWindow _progress;
    private readonly string _verb;

    public DispatcherFileOpUi(Window owner, ProgressWindow progress, string verb)
    {
        _owner = owner;
        _progress = progress;
        _verb = verb;
    }

    private T OnUi<T>(Func<T> f) => _owner.Dispatcher.Invoke(f);

    public OverwriteChoice AskOverwrite(string source, string target) => OnUi(() =>
    {
        string Describe(string p)
        {
            try
            {
                var fi = new FileInfo(p);
                return $"{FileOps.Format(fi.Length),10}   {fi.LastWriteTime:dd-MMM-yy HH:mm:ss}";
            }
            catch { return ""; }
        }
        string msg = $"File {Path.GetFileName(target)} already exists.\n\n" +
                     $"Existing: {Describe(target)}\n" +
                     $"New:      {Describe(source)}\n\nReplace it?";
        int r = ChoiceDialog.Show(_progress, "File exists", msg, "Replace", "Replace All", "Skip", "Skip All", "Abort");
        return r switch
        {
            0 => OverwriteChoice.Replace,
            1 => OverwriteChoice.ReplaceAll,
            2 => OverwriteChoice.Skip,
            3 => OverwriteChoice.SkipAll,
            _ => OverwriteChoice.Abort
        };
    });

    public bool AskContinueAfterError(string path, string message) => OnUi(() =>
        ChoiceDialog.Show(_progress, "WinOpus — Error", $"{_verb} failed on\n{path}\n\n{message}", "Skip", "Abort") == 0);

    public ProtectedChoice AskDeleteProtected(string path) => OnUi(() =>
    {
        int r = ChoiceDialog.Show(_progress, "Protected file",
            $"{path}\nis read-only (protected from deletion).\n\nDelete it anyway?",
            "Delete", "Delete All", "Skip", "Abort");
        return r switch
        {
            0 => ProtectedChoice.Delete,
            1 => ProtectedChoice.DeleteAll,
            2 => ProtectedChoice.Skip,
            _ => ProtectedChoice.Abort
        };
    });

    public bool Confirm(string message) => OnUi(() =>
        ChoiceDialog.Show(_progress, "WinOpus", message, "Proceed", "Cancel") == 0);

    private long _lastReport;

    public void Progress(string status, long done, long total)
    {
        long now = Environment.TickCount64;
        if (now - _lastReport < 50 && done < total) return; // at most ~20 updates a second
        _lastReport = now;
        _owner.Dispatcher.BeginInvoke(() => _progress.Report(status, done, total));
    }
}

/// <summary>Requesters for {Rs} {Rd} {Rf} {RF} and the MakeDir / Select prompts.</summary>
public static class Requesters
{
    public static string? Show(Window owner, RequesterKind kind, string title, string def)
    {
        switch (kind)
        {
            case RequesterKind.Directory:
            {
                var dlg = new OpenFolderDialog { Title = title };
                if (Directory.Exists(def)) dlg.InitialDirectory = def;
                return dlg.ShowDialog(owner) == true ? dlg.FolderName : null;
            }
            case RequesterKind.File:
            case RequesterKind.MultiFile:
            {
                var dlg = new OpenFileDialog
                {
                    Title = title,
                    Multiselect = kind == RequesterKind.MultiFile,
                    Filter = "All files (*.*)|*.*"
                };
                if (Directory.Exists(def)) dlg.InitialDirectory = def;
                else if (!string.IsNullOrEmpty(def))
                {
                    string? dir = Path.GetDirectoryName(def);
                    if (dir != null && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                    dlg.FileName = Path.GetFileName(def);
                }
                if (dlg.ShowDialog(owner) != true) return null;
                return kind == RequesterKind.MultiFile ? string.Join("\n", dlg.FileNames) : dlg.FileName;
            }
            default:
                return InputDialog.Prompt(owner, title, "WinOpus", def);
        }
    }
}

/// <summary>Internal text / hex viewer (Read, HexRead, SmartRead, captured output).</summary>
public static class TextViewer
{
    private const int MaxTextBytes = 8 * 1024 * 1024;
    private const int MaxHexBytes = 1024 * 1024;

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "", ".txt", ".text", ".md", ".log", ".ini", ".cfg", ".conf", ".nfo", ".diz", ".asc", ".readme", ".me",
        ".guide", ".rexx", ".rx", ".json", ".xml", ".csv", ".yml", ".yaml", ".toml", ".gitignore", ".editorconfig"
    };

    public static bool IsTextFile(string path) => TextExtensions.Contains(Path.GetExtension(path));

    public enum Mode { Text, Hex, Smart }

    public static void Open(Window owner, string filePath, Mode mode)
    {
        try
        {
            byte[] bytes = ReadHead(filePath, mode == Mode.Hex ? MaxHexBytes : MaxTextBytes, out long length);
            bool hex = mode == Mode.Hex || (mode == Mode.Smart && LooksBinary(bytes));
            string content = hex ? HexDump(bytes) : Decode(bytes);
            if (length > bytes.Length)
                content += $"\n\n… showing the first {bytes.Length:N0} of {length:N0} bytes.";
            Show(owner, $"WinOpus Viewer — {Path.GetFileName(filePath)}  ({(hex ? "HEX" : "TEXT")})", content);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, $"Could not read file:\n{ex.Message}", "WinOpus Reader");
        }
    }

    public static void Show(Window owner, string title, string content)
    {
        var viewer = new Window
        {
            Title = title,
            Width = 860,
            Height = 620,
            Background = Brushes.Black,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Content = new TextBox
            {
                Text = content,
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 13,
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x12)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                BorderThickness = new Thickness(0)
            }
        };
        viewer.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) viewer.Close(); };
        viewer.Show();
    }

    private static byte[] ReadHead(string path, int max, out long length)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        length = fs.Length;
        int count = (int)Math.Min(length, max);
        var buffer = new byte[count];
        int read = 0;
        while (read < count)
        {
            int n = fs.Read(buffer, read, count - read);
            if (n == 0) break;
            read += n;
        }
        if (read < count) Array.Resize(ref buffer, read);
        return buffer;
    }

    private static bool LooksBinary(byte[] bytes)
    {
        int sample = Math.Min(bytes.Length, 8192);
        int odd = 0;
        for (int i = 0; i < sample; i++)
        {
            byte b = bytes[i];
            if (b == 0) return true;
            if (b < 9 || (b > 13 && b < 32 && b != 27)) odd++;
        }
        return sample > 0 && odd * 10 > sample; // >10% control characters
    }

    /// <summary>UTF-8 when the bytes are valid UTF-8, otherwise ISO-8859-1 (what Amiga text uses).</summary>
    private static string Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static string HexDump(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length * 4 + 64);
        for (int i = 0; i < bytes.Length; i += 16)
        {
            sb.Append($"{i:X8}: ");
            for (int j = 0; j < 16; j++)
                sb.Append(i + j < bytes.Length ? $"{bytes[i + j]:X2} " : "   ");
            sb.Append(" | ");
            for (int j = 0; j < 16 && i + j < bytes.Length; j++)
            {
                byte b = bytes[i + j];
                sb.Append(b >= 32 && b <= 126 ? (char)b : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
