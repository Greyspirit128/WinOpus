using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Opus4Net;

public enum PaneRole
{
    Source,
    Destination,
    Off
}

public class FileSystemEntry : INotifyPropertyChanged
{
    private bool _isSelected;

    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long Size { get; set; }
    public DateTime LastModified { get; set; }
    public string Attributes { get; set; } = "----rwed";
    public string Extension { get; set; } = string.Empty;

    public string DisplaySize => IsDirectory ? "<DIR>" : FormatBytes(Size);
    public string DisplayDate => LastModified.ToString("dd-MMM-yy HH:mm");
    public string DisplayAttr => Attributes;

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024.0 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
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
    public string BackgroundHex { get; set; } = "#AAAAAA";
    public string ForegroundHex { get; set; } = "#000000";
    public string Tooltip { get; set; } = string.Empty;
    public string LeftArgs { get; set; } = string.Empty;
    public string RightArgs { get; set; } = string.Empty;
    public bool LeftIsExternal { get; set; }
    public bool RightIsExternal { get; set; }
    public bool LeftIsSequence { get; set; }
    public bool RightIsSequence { get; set; }
}

/// <summary>
/// A drive / device / mapping shown in the left column of the button bank.
/// Auto-detected drives plus optional user-defined mappings.
/// </summary>
public class DriveButton
{
    public string Label { get; set; } = string.Empty;       // "C:", "D:", "Docs"
    public string Path { get; set; } = string.Empty;         // "C:\", "D:\Projects"
    public string BackgroundHex { get; set; } = "#66AAAA";   // classic cyan-ish for devices
    public string ForegroundHex { get; set; } = "#000000";
    public bool IsAutomatic { get; set; } = true;            // from DriveInfo vs user mapping
    public string Tooltip { get; set; } = string.Empty;
}

public class UiTheme
{
    public string WindowBackground { get; set; } = "#888888";
    public string ListerBackground { get; set; } = "#AAAAAA";
    public string SourceHeader { get; set; } = "#FF8800";  // active / source — warm
    public string DestHeader { get; set; } = "#446688";  // inactive dest — muted
    public string ButtonBankBackground { get; set; } = "#777777";
    public string TopBarBackground { get; set; } = "#0055AA";
    public string TopBarForeground { get; set; } = "#FFFFFF";
    public string PathBarBackground { get; set; } = "#999999";
    public string DriveStripBackground { get; set; } = "#777777";
    public string DefaultButtonBackground { get; set; } = "#AAAAAA";
    public string DefaultButtonForeground { get; set; } = "#000000";
    public string SelectedItemBackground { get; set; } = "#0055AA";
    public string SelectedItemForeground { get; set; } = "#FFFFFF";
    public string DirectoryForeground { get; set; } = "#003399";
    public string DriveButtonBackground { get; set; } = "#66AAAA";
    public string DriveButtonForeground { get; set; } = "#000000";
}

public class DriveInfoEntry
{
    public string Name { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Display { get; set; } = string.Empty;
    public string RootPath { get; set; } = string.Empty;
    public long FreeSpace { get; set; }
    public long TotalSize { get; set; }
    public string FreeDisplay => FileSystemEntry.FormatBytes(FreeSpace);
}


public class LayoutSettings
{
    public int ButtonRows { get; set; } = 6;
    public int ButtonColumns { get; set; } = 4;
}
