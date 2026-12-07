using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using Opus4Net.Core;

namespace Opus4Net;

public enum PaneRole
{
    Source,
    Destination,
    Off
}

/// <summary>
/// Per-function flags from the DOpus 4 command editor (manual §3.6).
/// Stored as a number in buttons.json.
/// </summary>
[Flags]
public enum FunctionFlags
{
    None = 0,
    /// <summary>Working directory = source (this is also the default when neither CD flag is set).</summary>
    CdSource = 1,
    /// <summary>Working directory = destination.</summary>
    CdDestination = 2,
    /// <summary>Run the command once per selected entry ({f} / {o} take each entry in turn).</summary>
    DoAllFiles = 4,
    /// <summary>Don't wait for the program to finish.</summary>
    RunAsync = 8,
    /// <summary>Run in a console window that waits for a key before closing.</summary>
    OutputWindow = 16,
    /// <summary>Capture the program's output and show it in the text viewer.</summary>
    OutputToFile = 32,
    RescanSource = 64,
    RescanDestination = 128,
    /// <summary>Don't put quotes round file names from {f} {F} {o} {O}.</summary>
    NoFilenameQuote = 256,
    /// <summary>Selected directories expand to all the files inside them.</summary>
    RecursiveDirs = 512
}

public class FileSystemEntry : INotifyPropertyChanged
{
    private bool _isSelected;
    private long _size;
    private bool _sizeKnown;

    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    /// <summary>An entry of the DRIVES: list. Never a target for file operations.</summary>
    public bool IsDrive { get; set; }
    public DateTime LastModified { get; set; }
    public string Attributes { get; set; } = "----rwed";
    public string Extension { get; set; } = string.Empty;

    public long Size
    {
        get => _size;
        set { if (_size != value) { _size = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplaySize)); } }
    }

    /// <summary>True once a directory's size has been counted (GetSizes).</summary>
    public bool SizeKnown
    {
        get => _sizeKnown;
        set { if (_sizeKnown != value) { _sizeKnown = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplaySize)); } }
    }

    public string DisplaySize =>
        IsDrive ? FormatBytes(Size) + " free"
        : IsDirectory ? (SizeKnown ? FormatBytes(Size) : "<DIR>")
        : FormatBytes(Size);

    public string DisplayDate => IsDrive ? "" : LastModified.ToString("dd-MMM-yy HH:mm");
    public string DisplayAttr => Attributes;

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public static string FormatBytes(long bytes) => FileOps.Format(bytes);

    /// <summary>
    /// Amiga-style protection string "hsparwed" built from Windows attributes:
    /// h hidden, s system, a archive, r always, w/d unless read-only, e for executables.
    /// (p, "pure", has no Windows equivalent.)
    /// </summary>
    public static string FormatAttributes(FileAttributes attrs, string name, bool isDirectory)
    {
        bool ro = (attrs & FileAttributes.ReadOnly) != 0;
        bool exe = !isDirectory && Path.GetExtension(name).ToLowerInvariant() is ".exe" or ".com" or ".bat" or ".cmd" or ".ps1" or ".msi";
        char[] c =
        {
            (attrs & FileAttributes.Hidden) != 0 ? 'h' : '-',
            (attrs & FileAttributes.System) != 0 ? 's' : '-',
            '-',
            (attrs & FileAttributes.Archive) != 0 ? 'a' : '-',
            'r',
            ro ? '-' : 'w',
            exe ? 'e' : '-',
            ro ? '-' : 'd'
        };
        return new string(c);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class DopusButton
{
    public string Label { get; set; } = string.Empty;
    public string LeftCommand { get; set; } = string.Empty;
    public string RightCommand { get; set; } = string.Empty;
    /// <summary>Empty = use the theme's default button colour.</summary>
    public string BackgroundHex { get; set; } = string.Empty;
    public string ForegroundHex { get; set; } = string.Empty;
    public string Tooltip { get; set; } = string.Empty;
    public string LeftArgs { get; set; } = string.Empty;
    public string RightArgs { get; set; } = string.Empty;
    public bool LeftIsExternal { get; set; }
    public bool RightIsExternal { get; set; }
    /// <summary>Also treat "||" as a step separator (newlines always separate steps).</summary>
    public bool LeftIsSequence { get; set; }
    public bool RightIsSequence { get; set; }
    public FunctionFlags LeftFlags { get; set; }
    public FunctionFlags RightFlags { get; set; }
}

/// <summary>
/// A drive / device / mapping shown in the left column of the button bank.
/// Auto-detected drives plus optional user-defined mappings.
/// </summary>
public class DriveButton
{
    public string Label { get; set; } = string.Empty;       // "C:", "D:", "Docs"
    public string Path { get; set; } = string.Empty;         // "C:\", "D:\Projects"
    public string BackgroundHex { get; set; } = string.Empty;
    public string ForegroundHex { get; set; } = string.Empty;
    /// <summary>
    /// True for detected drives. In drives.json such an entry only stores a colour override
    /// for that drive letter.
    /// </summary>
    public bool IsAutomatic { get; set; } = true;
    public string Tooltip { get; set; } = string.Empty;
}

public class UiTheme
{
    /// <summary>Bumped when a migration has been applied, so it only runs once.</summary>
    public int ThemeVersion { get; set; } = 2;
    public string WindowBackground { get; set; } = "#888888";
    public string ListerBackground { get; set; } = "#AAAAAA";
    public string SourceHeader { get; set; } = "#FF8800";  // active / source — warm
    public string DestHeader { get; set; } = "#446688";    // inactive dest — muted
    public string ButtonBankBackground { get; set; } = "#777777";
    public string TopBarBackground { get; set; } = "#0055AA";
    public string TopBarForeground { get; set; } = "#FFFFFF";
    public string PathBarBackground { get; set; } = "#999999";
    public string DriveStripBackground { get; set; } = "#666666";
    public string DefaultButtonBackground { get; set; } = "#AAAAAA";
    public string DefaultButtonForeground { get; set; } = "#000000";
    public string SelectedItemBackground { get; set; } = "#0055AA";
    public string SelectedItemForeground { get; set; } = "#FFFFFF";
    public string DirectoryForeground { get; set; } = "#003399";
    public string FileForeground { get; set; } = "#000000";
    public string DriveButtonBackground { get; set; } = "#66AAAA";
    public string DriveButtonForeground { get; set; } = "#000000";
    /// <summary>Button bevel: top/left edge and bottom/right edge.</summary>
    public string BevelLight { get; set; } = "#FFFFFF";
    public string BevelDark { get; set; } = "#000000";
    /// <summary>Install a Topaz TrueType font and pick it here for the real thing.</summary>
    public string ButtonFont { get; set; } = "Consolas";
    public double ButtonFontSize { get; set; } = 13;
    public string ListerFont { get; set; } = "Consolas";
    public double ListerFontSize { get; set; } = 12;
}

/// <summary>layout.json — button grid size plus the Operations options.</summary>
public class LayoutSettings
{
    public int ButtonRows { get; set; } = 6;
    public int ButtonColumns { get; set; } = 4;
    /// <summary>Height of one bank row in pixels (DOpus 4 rows are short).</summary>
    public int ButtonHeight { get; set; } = 18;
    /// <summary>What to do when a copied file already exists (manual §3.17.1).</summary>
    public ReplacePolicy ReplacePolicy { get; set; } = ReplacePolicy.Ask;
    /// <summary>Delete sends to the Recycle Bin. Shift+Del always deletes permanently.</summary>
    public bool DeleteToRecycleBin { get; set; } = true;
    public bool ConfirmDelete { get; set; } = true;
}

/// <summary>
/// The one place the default button bank is defined: laid out like the Directory Opus 4 bank,
/// 7 columns × 6 rows, each column a colour group. Filled column by column, as DOpus shows it.
/// </summary>
public static class DefaultButtons
{
    public const int Rows = 6;
    public const int Columns = 7;
    public const int DefaultSlots = Rows * Columns;

    // Colours sampled from DOpus 4 on an Amiga (default palette).
    public const string Grey = "#ADAAAD", Blue = "#0055BD", Purple = "#730073", Orange = "#EFAA42",
                        Black = "#000000", Red = "#CA0000", Yellow = "#FFFF00", Plum = "#6B006B", White = "#FFFFFF";

    private static DopusButton B(string label, string bg, string fg, string left, string right = "", string tip = "")
        => new() { Label = label, BackgroundHex = bg, ForegroundHex = fg, LeftCommand = left, RightCommand = right, Tooltip = tip };

    private static DopusButton Ext(string label, string bg, string fg, string program, string args, FunctionFlags flags, string tip)
        => new() { Label = label, BackgroundHex = bg, ForegroundHex = fg, LeftCommand = program, LeftArgs = args, LeftIsExternal = true, LeftFlags = flags, Tooltip = tip };

    public static List<DopusButton> Create()
    {
        var columns = new List<DopusButton?[]>
        {
            new DopusButton?[]
            {
                B("All", Blue, Yellow, "ALL", "TOGGLE", "LMB: select all  •  RMB: toggle"),
                B("None", Blue, Yellow, "NONE"),
                B("Parent", Blue, Yellow, "PARENT", "ROOT", "LMB: parent  •  RMB: root"),
                B("Root", Blue, Yellow, "ROOT", "DRIVES", "LMB: root  •  RMB: drives"),
                B("Drives", Blue, Yellow, "DRIVES"),
                B("Rescan", Blue, Yellow, "RESCAN"),
            },
            new DopusButton?[]
            {
                B("Copy", Purple, Yellow, "COPY", "COPYAS", "LMB: copy  •  RMB: copy as"),
                B("Move", Purple, Yellow, "MOVE", "MOVEAS", "LMB: move  •  RMB: move as"),
                B("Rename", Purple, Yellow, "RENAME"),
                B("Clone", Purple, Yellow, "CLONE", "", "Copy within the source directory under new names"),
                B("Swap", Purple, Yellow, "SWAP", "COPYWINDOW", "LMB: swap windows  •  RMB: source dir in both"),
                B("DELETE", Red, White, "DELETE"),
            },
            new DopusButton?[]
            {
                B("Makedir", Orange, Plum, "MAKEDIR"),
                B("Select", Orange, Plum, "SELECT", "", "Select by AmigaDOS pattern, e.g. #?.txt"),
                B("GetSizes", Orange, Plum, "GETSIZES", "", "Count sizes of selected directories"),
                B("Toggle", Orange, Plum, "TOGGLE"),
                B("Other", Orange, Plum, "OTHERWINDOW", "", "Make the other window active (Space)"),
                null,
            },
            new DopusButton?[]
            {
                Ext("CMD", Black, Orange, "cmd.exe", "/k", FunctionFlags.RunAsync, "Command prompt in the source directory"),
                Ext("PowerShell", Black, Orange, "powershell.exe", "-NoExit", FunctionFlags.RunAsync, "PowerShell in the source directory"),
                Ext("Explorer", Black, Orange, "explorer.exe", "\"{s}\"", FunctionFlags.RunAsync, "Open the source directory in Explorer"),
                null, null, null,
            },
            new DopusButton?[]
            {
                B("Run", Orange, Plum, "RUN", "", "Open selected entries with their programs"),
                Ext("Dir", Orange, Plum, "dir", "/o:gn", FunctionFlags.OutputToFile, "Example: program output in the viewer"),
                null, null, null, null,
            },
            new DopusButton?[] { null, null, null, null, null, null },
            new DopusButton?[]
            {
                B("Read", Red, Yellow, "READ", "HEXREAD", "LMB: text viewer  •  RMB: hex viewer"),
                B("Hex Read", Red, Yellow, "HEXREAD"),
                B("Show", Red, Yellow, "SMARTREAD", "", "Text or hex, whichever suits the file"),
                B("Play", Red, Yellow, "RUN", "", "Open with the associated program"),
                Ext("Edit", Red, Yellow, "notepad.exe", "{f}", FunctionFlags.RunAsync | FunctionFlags.DoAllFiles, "Edit each selected file"),
                null,
            },
        };

        // UniformGrid fills row by row; DOpus groups by column.
        var list = new List<DopusButton>(DefaultSlots);
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
                list.Add(columns[c][r] ?? new DopusButton());
        return list;
    }
}
