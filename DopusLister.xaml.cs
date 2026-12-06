using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Opus4Net;

public partial class DopusLister : UserControl
{
    public ObservableCollection<FileSystemEntry> Entries { get; } = new();
    public string CurrentPath { get; private set; } = string.Empty;
    public PaneRole Role { get; private set; } = PaneRole.Off;

    /// <summary>
    /// True = left pane: outer edge is left (parent), inner edge is right (root).
    /// False = right pane: outer edge is right (parent), inner edge is left (root).
    /// </summary>
    public bool IsLeftPane { get; set; } = true;

    public event Action<DopusLister>? Activated;
    public event Action<string>? FileDoubleClicked;

    private bool _suppressSelectionSync;
    private UiTheme? _theme;

    public DopusLister()
    {
        InitializeComponent();
        FileListView.ItemsSource = Entries;
        UpdateEdgeTooltips();
    }

    public void SetRole(PaneRole role)
    {
        Role = role;
        if (_theme != null)
            ApplyRoleColors(_theme);
        else
        {
            switch (role)
            {
                case PaneRole.Source:
                    HeaderBar.Background = new SolidColorBrush(Color.FromRgb(0x00, 0x55, 0xAA));
                    RoleBadge.Text = "SOURCE";
                    break;
                case PaneRole.Destination:
                    HeaderBar.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x88, 0x00));
                    RoleBadge.Text = "DESTINATION";
                    break;
                default:
                    HeaderBar.Background = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66));
                    RoleBadge.Text = "INACTIVE";
                    break;
            }
        }
    }

    public void UpdateEdgeTooltips()
    {
        // Manual: only OUTERMOST border is the hidden Parent button.
        // LMB = Parent, RMB = Root. Inner edge is inactive.
        if (IsLeftPane)
        {
            LeftEdge.ToolTip = "LMB: Parent   RMB: Root";
            LeftEdge.Cursor = Cursors.Hand;
            LeftEdge.IsHitTestVisible = true;
            RightEdge.ToolTip = null;
            RightEdge.Cursor = Cursors.Arrow;
            RightEdge.IsHitTestVisible = false;
            RightEdge.Background = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));
        }
        else
        {
            RightEdge.ToolTip = "LMB: Parent   RMB: Root";
            RightEdge.Cursor = Cursors.Hand;
            RightEdge.IsHitTestVisible = true;
            LeftEdge.ToolTip = null;
            LeftEdge.Cursor = Cursors.Arrow;
            LeftEdge.IsHitTestVisible = false;
            LeftEdge.Background = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));
        }
    }

    public void LoadDirectory(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || path.Equals("DRIVES:", StringComparison.OrdinalIgnoreCase))
            {
                ShowDrives();
                return;
            }

            var dirInfo = new DirectoryInfo(path);
            if (!dirInfo.Exists)
            {
                MessageBox.Show($"Path does not exist:\n{path}", "WinOpus", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Entries.Clear();
            CurrentPath = dirInfo.FullName;
            PathTextBox.Text = CurrentPath;

            int dirCount = 0, fileCount = 0;
            long totalBytes = 0;

            foreach (var dir in dirInfo.GetDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    Entries.Add(new FileSystemEntry
                    {
                        Name = dir.Name,
                        FullPath = dir.FullName,
                        IsDirectory = true,
                        LastModified = dir.LastWriteTime,
                        Attributes = FormatAttributes(dir.Attributes)
                    });
                    dirCount++;
                }
                catch { }
            }

            foreach (var file in dirInfo.GetFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    Entries.Add(new FileSystemEntry
                    {
                        Name = file.Name,
                        FullPath = file.FullName,
                        IsDirectory = false,
                        Size = file.Length,
                        LastModified = file.LastWriteTime,
                        Extension = file.Extension,
                        Attributes = FormatAttributes(file.Attributes)
                    });
                    fileCount++;
                    totalBytes += file.Length;
                }
                catch { }
            }

            StatsText.Text = $"{dirCount} dirs, {fileCount} files  •  {FileSystemEntry.FormatBytes(totalBytes)}";
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show("Access Denied to this directory.", "WinOpus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error loading directory:\n{ex.Message}", "WinOpus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void ShowDrives()
    {
        Entries.Clear();
        CurrentPath = "DRIVES:";
        PathTextBox.Text = "DRIVES:";
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            try
            {
                Entries.Add(new FileSystemEntry
                {
                    Name = $"{drive.Name} [{(string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.DriveType.ToString() : drive.VolumeLabel)}]",
                    FullPath = drive.RootDirectory.FullName,
                    IsDirectory = true,
                    Size = drive.TotalFreeSpace,
                    LastModified = DateTime.Now,
                    Attributes = "----rwed"
                });
            }
            catch { }
        }
        StatsText.Text = $"{Entries.Count} devices";
    }

    public void RefreshDirectory() => LoadDirectory(CurrentPath);

    public void NavigateParent()
    {
        if (CurrentPath == "DRIVES:" || string.IsNullOrEmpty(CurrentPath)) return;
        var parent = Directory.GetParent(CurrentPath);
        if (parent != null)
            LoadDirectory(parent.FullName);
        else
            ShowDrives();
    }

    public void NavigateRoot()
    {
        if (CurrentPath == "DRIVES:") return;
        string? root = Path.GetPathRoot(CurrentPath);
        if (!string.IsNullOrEmpty(root) && !string.Equals(root, CurrentPath, StringComparison.OrdinalIgnoreCase))
            LoadDirectory(root);
        else
            ShowDrives();
    }

    public IEnumerable<FileSystemEntry> GetSelectedEntries()
    {
        if (FileListView.SelectedItems.Count > 0)
            return FileListView.SelectedItems.Cast<FileSystemEntry>();
        return Entries.Where(e => e.IsSelected);
    }

    public void SelectAll(bool select)
    {
        _suppressSelectionSync = true;
        try
        {
            if (select) FileListView.SelectAll();
            else FileListView.UnselectAll();
            foreach (var item in Entries)
                item.IsSelected = select;
        }
        finally { _suppressSelectionSync = false; }
    }

    public void InvertSelection()
    {
        _suppressSelectionSync = true;
        try
        {
            foreach (var item in Entries)
                item.IsSelected = !item.IsSelected;
            FileListView.SelectedItems.Clear();
            foreach (var item in Entries.Where(e => e.IsSelected))
                FileListView.SelectedItems.Add(item);
        }
        finally { _suppressSelectionSync = false; }
    }

    // Kept so older CommandEngine RESCAN calls compile; no-op without side strip
    public void RefreshDriveStrip() { }

    private static string FormatAttributes(FileAttributes attrs)
    {
        char r = (attrs & FileAttributes.ReadOnly) != 0 ? 'r' : '-';
        char h = (attrs & FileAttributes.Hidden) != 0 ? 'h' : '-';
        char s = (attrs & FileAttributes.System) != 0 ? 's' : '-';
        char a = (attrs & FileAttributes.Archive) != 0 ? 'a' : '-';
        char d = (attrs & FileAttributes.Directory) != 0 ? 'd' : '-';
        return $"----{r}{h}{s}{a}".Length >= 8 ? $"----{r}{h}{s}{a}"[..8] : $"----{r}{h}{s}{a}{d}";
    }

    // ---------- Theme ----------
    public void ApplyTheme(UiTheme theme)
    {
        _theme = theme;
        try
        {
            Background = BrushFrom(theme.ListerBackground);
            FileListView.Background = BrushFrom(theme.ListerBackground);
            if (PathTextBox.Parent is Grid pathGrid)
                pathGrid.Background = BrushFrom(theme.PathBarBackground);
        }
        catch { }
        ApplyRoleColors(theme);
    }

    public void ApplyRoleColors(UiTheme theme)
    {
        _theme = theme;
        try
        {
            switch (Role)
            {
                case PaneRole.Source:
                    HeaderBar.Background = BrushFrom(theme.SourceHeader);
                    RoleBadge.Text = "SOURCE";
                    break;
                case PaneRole.Destination:
                    HeaderBar.Background = BrushFrom(theme.DestHeader);
                    RoleBadge.Text = "DESTINATION";
                    break;
                default:
                    HeaderBar.Background = BrushFrom("#666666");
                    RoleBadge.Text = "INACTIVE";
                    break;
            }
        }
        catch { }
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }

    // ---------- Events ----------
    private void HeaderBar_Click(object sender, MouseButtonEventArgs e) => Activated?.Invoke(this);
    private void FileListView_PreviewMouseDown(object sender, MouseButtonEventArgs e) => Activated?.Invoke(this);

    private void FileListView_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FileListView.SelectedItem is FileSystemEntry entry)
        {
            if (entry.IsDirectory) LoadDirectory(entry.FullPath);
            else FileDoubleClicked?.Invoke(entry.FullPath);
        }
    }

    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionSync) return;
        foreach (FileSystemEntry item in e.RemovedItems) item.IsSelected = false;
        foreach (FileSystemEntry item in e.AddedItems) item.IsSelected = true;
    }

    private void FileListView_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && FileListView.SelectedItem is FileSystemEntry entry)
        {
            if (entry.IsDirectory) LoadDirectory(entry.FullPath);
            else FileDoubleClicked?.Invoke(entry.FullPath);
            e.Handled = true;
        }
        else if (e.Key == Key.Back) { NavigateParent(); e.Handled = true; }
        else if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        { SelectAll(true); e.Handled = true; }
        else if (e.Key == Key.I && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        { InvertSelection(); e.Handled = true; }
    }

    private void LeftEdge_Click(object sender, MouseButtonEventArgs e)
    {
        if (!IsLeftPane) return; // only outer edge on left pane
        Activated?.Invoke(this);
        if (e.ChangedButton == MouseButton.Right)
            NavigateRoot();
        else
            NavigateParent();
        e.Handled = true;
    }

    private void RightEdge_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsLeftPane) return; // only outer edge on right pane
        Activated?.Invoke(this);
        if (e.ChangedButton == MouseButton.Right)
            NavigateRoot();
        else
            NavigateParent();
        e.Handled = true;
    }

    private void Edge_Enter(object sender, MouseEventArgs e)
    {
        if (sender is Border b && b.IsHitTestVisible)
            b.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x88, 0x00));
    }

    private void Edge_Leave(object sender, MouseEventArgs e)
    {
        if (sender is Border b)
            b.Background = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));
    }

    private void PathTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            LoadDirectory(PathTextBox.Text.Trim());
            e.Handled = true;
        }
    }

    private void ParentBtn_Click(object sender, RoutedEventArgs e)
    {
        Activated?.Invoke(this);
        NavigateParent();
    }

    private void RootBtn_Click(object sender, RoutedEventArgs e)
    {
        Activated?.Invoke(this);
        NavigateRoot();
    }

    private void DrivesBtn_Click(object sender, RoutedEventArgs e)
    {
        Activated?.Invoke(this);
        ShowDrives();
    }
}
