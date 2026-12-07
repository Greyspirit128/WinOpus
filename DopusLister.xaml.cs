using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Opus4Net.Core;

namespace Opus4Net;

public partial class DopusLister : UserControl
{
    public const string DrivesPath = "DRIVES:";

    public ObservableCollection<FileSystemEntry> Entries { get; private set; } = new();
    public string CurrentPath { get; private set; } = string.Empty;
    public PaneRole Role { get; private set; } = PaneRole.Off;

    /// <summary>Free bytes on the volume shown (−1 if unknown). Used for GetSizes' "fits" check.</summary>
    public long FreeSpace { get; private set; } = -1;

    /// <summary>
    /// True = left pane: the hidden Parent button is the far-left border.
    /// False = right pane: it is the far-right border (manual §1.5.3).
    /// </summary>
    public bool IsLeftPane { get; set; } = true;

    public bool IsShowingDrives => CurrentPath == DrivesPath;

    public event Action<DopusLister>? Activated;
    /// <summary>A file was double-clicked or Enter was pressed on it.</summary>
    public event Action<DopusLister, FileSystemEntry>? FileOpened;
    /// <summary>Space pressed: make the other window active (manual §1.5.3).</summary>
    public event Action<DopusLister>? OtherWindowRequested;

    private UiTheme _theme = new();
    private int _loadGeneration;
    private bool _statsPending;
    private string _statsSuffix = "";

    // drag-select state
    private bool _dragging;
    private bool _dragState;
    private int _dragLastIndex = -1;
    private FileSystemEntry? _clickEntry;
    private bool _clickEntryWasSelected;

    public DopusLister()
    {
        InitializeComponent();
        FileListView.ItemsSource = Entries;
        IsKeyboardFocusWithinChanged += (_, e) =>
        {
            // Keyboard focus (Tab, clicking the directory field) also activates the window, so
            // keyboard commands like Del always act on the window the user is in.
            if ((bool)e.NewValue) Activated?.Invoke(this);
        };
        UpdateEdgeTooltips();
    }

    // =====================================================================
    //  Role / theme
    // =====================================================================

    public void SetRole(PaneRole role)
    {
        Role = role;
        ApplyRoleColors(_theme);
    }

    public void UpdateEdgeTooltips()
    {
        var inactive = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));
        if (IsLeftPane)
        {
            LeftEdge.ToolTip = "LMB: Parent   RMB: Root";
            LeftEdge.Cursor = Cursors.Hand;
            LeftEdge.IsHitTestVisible = true;
            RightEdge.ToolTip = null;
            RightEdge.Cursor = Cursors.Arrow;
            RightEdge.IsHitTestVisible = false;
            RightEdge.Background = inactive;
        }
        else
        {
            RightEdge.ToolTip = "LMB: Parent   RMB: Root";
            RightEdge.Cursor = Cursors.Hand;
            RightEdge.IsHitTestVisible = true;
            LeftEdge.ToolTip = null;
            LeftEdge.Cursor = Cursors.Arrow;
            LeftEdge.IsHitTestVisible = false;
            LeftEdge.Background = inactive;
        }
    }

    public void ApplyTheme(UiTheme theme)
    {
        _theme = theme;
        Background = BrushFrom(theme.ListerBackground);
        FileListView.Background = BrushFrom(theme.ListerBackground);
        PathBar.Background = BrushFrom(theme.PathBarBackground);
        Resources["SelBg"] = BrushFrom(theme.SelectedItemBackground);
        Resources["SelFg"] = BrushFrom(theme.SelectedItemForeground);
        Resources["DirFg"] = BrushFrom(theme.DirectoryForeground);
        Resources["FileFg"] = BrushFrom(theme.FileForeground);
        FontFamily = new FontFamily(string.IsNullOrWhiteSpace(theme.ListerFont) ? "Consolas" : theme.ListerFont);
        FontSize = Math.Clamp(theme.ListerFontSize, 6, 40);
        ApplyRoleColors(theme);
    }

    public void ApplyRoleColors(UiTheme theme)
    {
        _theme = theme;
        switch (Role)
        {
            case PaneRole.Source:
                HeaderBar.Background = BrushFrom(theme.SourceHeader);
                RoleBadge.Text = "SOURCE";
                break;
            case PaneRole.Destination:
                HeaderBar.Background = BrushFrom(theme.DestHeader);
                RoleBadge.Text = "DEST";
                break;
            default:
                HeaderBar.Background = BrushFrom("#666666");
                RoleBadge.Text = "OFF";
                break;
        }
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }

    // =====================================================================
    //  Loading
    // =====================================================================

    /// <summary>Fire-and-forget convenience wrapper.</summary>
    public void LoadDirectory(string path) => _ = LoadDirectoryAsync(path);

    /// <summary>
    /// Reads a directory on a worker thread. The lister only changes once the read has
    /// succeeded, so an unreadable folder leaves you where you were.
    /// </summary>
    /// <param name="reselect">Names to select again after the read (used by Rescan).</param>
    public async Task<bool> LoadDirectoryAsync(string path, IReadOnlyCollection<string>? reselect = null)
    {
        path = (path ?? "").Trim().Trim('"');
        int generation = ++_loadGeneration;
        bool drives = string.IsNullOrEmpty(path) || path.Equals(DrivesPath, StringComparison.OrdinalIgnoreCase);

        DirectoryListing listing;
        try
        {
            listing = await Task.Run(() => drives ? ReadDrives() : ReadDirectory(path));
        }
        catch (Exception ex)
        {
            if (generation != _loadGeneration) return false;
            string msg = ex switch
            {
                UnauthorizedAccessException => $"Access denied:\n{path}",
                DirectoryNotFoundException => $"Directory not found:\n{path}",
                _ => $"Could not read {path}:\n{ex.Message}"
            };
            MessageBox.Show(Window.GetWindow(this), msg, "WinOpus", MessageBoxButton.OK, MessageBoxImage.Warning);
            PathTextBox.Text = CurrentPath;
            return false;
        }

        if (generation != _loadGeneration) return false; // a newer read superseded this one

        if (reselect != null && reselect.Count > 0)
        {
            var set = new HashSet<string>(reselect, StringComparer.OrdinalIgnoreCase);
            foreach (var e in listing.Entries)
                if (set.Contains(e.Name)) e.IsSelected = true;
        }

        foreach (var e in Entries) e.PropertyChanged -= Entry_PropertyChanged;
        Entries = new ObservableCollection<FileSystemEntry>(listing.Entries);
        foreach (var e in Entries) e.PropertyChanged += Entry_PropertyChanged;
        FileListView.ItemsSource = Entries;

        CurrentPath = listing.Path;
        PathTextBox.Text = listing.Path;
        DiskText.Text = listing.DiskInfo;
        FreeSpace = listing.FreeSpace;
        _statsSuffix = "";
        UpdateStats();
        return true;
    }

    public Task<bool> RefreshAsync(bool keepSelection = true)
    {
        var names = keepSelection ? Entries.Where(e => e.IsSelected).Select(e => e.Name).ToList() : null;
        return LoadDirectoryAsync(CurrentPath, names);
    }

    public void RefreshDirectory() => _ = RefreshAsync();

    private sealed record DirectoryListing(string Path, List<FileSystemEntry> Entries, string DiskInfo, long FreeSpace);

    private static DirectoryListing ReadDirectory(string path)
    {
        var dirInfo = new DirectoryInfo(path);
        if (!dirInfo.Exists) throw new DirectoryNotFoundException();

        var dirs = new List<FileSystemEntry>();
        var files = new List<FileSystemEntry>();
        // EnumerateFileSystemInfos throws UnauthorizedAccessException up front for unreadable folders.
        foreach (var info in dirInfo.EnumerateFileSystemInfos())
        {
            try
            {
                if (info is DirectoryInfo d)
                    dirs.Add(new FileSystemEntry
                    {
                        Name = d.Name,
                        FullPath = d.FullName,
                        IsDirectory = true,
                        LastModified = d.LastWriteTime,
                        Attributes = FileSystemEntry.FormatAttributes(d.Attributes, d.Name, true)
                    });
                else if (info is FileInfo f)
                    files.Add(new FileSystemEntry
                    {
                        Name = f.Name,
                        FullPath = f.FullName,
                        Size = f.Length,
                        LastModified = f.LastWriteTime,
                        Extension = f.Extension,
                        Attributes = FileSystemEntry.FormatAttributes(f.Attributes, f.Name, false)
                    });
            }
            catch { /* entry vanished or unreadable: skip it */ }
        }

        var all = dirs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                      .Concat(files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                      .ToList();

        string disk = "";
        long free = -1;
        try
        {
            string? root = Path.GetPathRoot(dirInfo.FullName);
            if (!string.IsNullOrEmpty(root) && !root.StartsWith(@"\\"))
            {
                var di = new DriveInfo(root);
                string label = string.IsNullOrWhiteSpace(di.VolumeLabel) ? di.Name.TrimEnd('\\') : di.VolumeLabel;
                free = di.AvailableFreeSpace;
                disk = $"{label}  {FileSystemEntry.FormatBytes(free)} free";
            }
            else disk = root ?? "";
        }
        catch { }

        return new DirectoryListing(dirInfo.FullName, all, disk, free);
    }

    private static DirectoryListing ReadDrives()
    {
        var list = new List<FileSystemEntry>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.DriveType.ToString() : drive.VolumeLabel;
                list.Add(new FileSystemEntry
                {
                    Name = $"{drive.Name.TrimEnd('\\')}  [{label}]",
                    FullPath = drive.RootDirectory.FullName,
                    IsDirectory = true,
                    IsDrive = true,
                    Size = drive.AvailableFreeSpace,
                    Attributes = ""
                });
            }
            catch { }
        }
        return new DirectoryListing(DrivesPath, list, "Devices", -1);
    }

    // =====================================================================
    //  Navigation
    // =====================================================================

    public Task<bool> NavigateParentAsync()
    {
        if (IsShowingDrives || string.IsNullOrEmpty(CurrentPath)) return Task.FromResult(false);
        var parent = Directory.GetParent(CurrentPath);
        return LoadDirectoryAsync(parent?.FullName ?? DrivesPath);
    }

    public Task<bool> NavigateRootAsync()
    {
        if (IsShowingDrives) return Task.FromResult(false);
        string? root = Path.GetPathRoot(CurrentPath);
        bool atRoot = string.IsNullOrEmpty(root) || string.Equals(root.TrimEnd('\\'), CurrentPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        return LoadDirectoryAsync(atRoot ? DrivesPath : root!);
    }

    public Task<bool> ShowDrivesAsync() => LoadDirectoryAsync(DrivesPath);

    public void NavigateParent() => _ = NavigateParentAsync();
    public void NavigateRoot() => _ = NavigateRootAsync();
    public void ShowDrives() => _ = ShowDrivesAsync();

    /// <summary>Enter a directory or drive entry.</summary>
    public void Open(FileSystemEntry entry)
    {
        entry.IsSelected = false;
        if (entry.IsDirectory) LoadDirectory(entry.FullPath);
        else FileOpened?.Invoke(this, entry);
    }

    // =====================================================================
    //  Selection
    // =====================================================================

    public IEnumerable<FileSystemEntry> GetSelectedEntries() => Entries.Where(e => e.IsSelected);

    public void SelectAll(bool select)
    {
        foreach (var item in Entries) item.IsSelected = select;
    }

    public void InvertSelection()
    {
        foreach (var item in Entries) item.IsSelected = !item.IsSelected;
    }

    public void Deselect(IEnumerable<FileSystemEntry> entries)
    {
        foreach (var e in entries) e.IsSelected = false;
    }

    /// <summary>Adds entries whose names match an AmigaDOS pattern to the selection.</summary>
    public int SelectByPattern(string pattern, bool onlyFiles, bool onlyDirs)
    {
        var rx = AmigaPattern.ToRegex(pattern);
        int n = 0;
        foreach (var e in Entries)
        {
            if (onlyFiles && e.IsDirectory) continue;
            if (onlyDirs && !e.IsDirectory) continue;
            if (rx.IsMatch(e.Name)) { e.IsSelected = true; n++; }
        }
        return n;
    }

    /// <summary>Extra text after the statistics (GetSizes' "fits" indicator). Cleared on reload.</summary>
    public void SetStatsSuffix(string suffix)
    {
        _statsSuffix = suffix;
        UpdateStats();
    }

    private void Entry_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(FileSystemEntry.IsSelected) or nameof(FileSystemEntry.Size))) return;
        if (_statsPending) return;
        _statsPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _statsPending = false;
            UpdateStats();
        });
    }

    /// <summary>DOpus title-bar statistics: selected/total directories, files and bytes.</summary>
    private void UpdateStats()
    {
        if (IsShowingDrives)
        {
            StatsText.Text = $"{Entries.Count} devices";
            return;
        }
        int dirs = 0, dirsSel = 0, files = 0, filesSel = 0;
        long bytes = 0, bytesSel = 0;
        foreach (var e in Entries)
        {
            if (e.IsDirectory)
            {
                dirs++;
                if (e.IsSelected) dirsSel++;
                if (e.SizeKnown) { bytes += e.Size; if (e.IsSelected) bytesSel += e.Size; }
            }
            else
            {
                files++;
                bytes += e.Size;
                if (e.IsSelected) { filesSel++; bytesSel += e.Size; }
            }
        }
        StatsText.Text = $"D {dirsSel}/{dirs}  F {filesSel}/{files}  {FileSystemEntry.FormatBytes(bytesSel)}/{FileSystemEntry.FormatBytes(bytes)}{_statsSuffix}";
    }

    // =====================================================================
    //  Mouse: DOpus click-to-toggle and drag-select (manual §1.5.3)
    // =====================================================================

    private FileSystemEntry? EntryAt(DependencyObject? element)
    {
        if (element == null) return null;
        var container = ItemsControl.ContainerFromElement(FileListView, element) as ListViewItem;
        return container?.DataContext as FileSystemEntry;
    }

    private FileSystemEntry? EntryAtPoint(Point p)
    {
        var hit = FileListView.InputHitTest(p) as DependencyObject;
        return EntryAt(hit);
    }

    private void FileListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Activated?.Invoke(this);
        var entry = EntryAt(e.OriginalSource as DependencyObject);
        if (entry == null) return; // header, scrollbar, empty space: normal behaviour

        e.Handled = true;
        FileListView.Focus();

        if (e.ClickCount == 2 && ReferenceEquals(entry, _clickEntry))
        {
            // Double-click: undo the toggle from the first click and open the entry.
            entry.IsSelected = _clickEntryWasSelected;
            _dragging = false;
            FileListView.ReleaseMouseCapture();
            Open(entry);
            return;
        }

        _clickEntry = entry;
        _clickEntryWasSelected = entry.IsSelected;
        _dragState = !entry.IsSelected;
        entry.IsSelected = _dragState;
        _dragLastIndex = Entries.IndexOf(entry);
        _dragging = true;
        FileListView.CaptureMouse();

        if (FileListView.ItemContainerGenerator.ContainerFromItem(entry) is ListViewItem item)
            item.Focus();
    }

    private void FileListView_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        Point p = e.GetPosition(FileListView);

        // Auto-scroll when dragging above or below the list.
        if (p.Y < 0 && _dragLastIndex > 0)
            ApplyDragRange(_dragLastIndex - 1);
        else if (p.Y > FileListView.ActualHeight && _dragLastIndex < Entries.Count - 1)
            ApplyDragRange(_dragLastIndex + 1);
        else
        {
            var entry = EntryAtPoint(new Point(Math.Clamp(p.X, 2, Math.Max(2, FileListView.ActualWidth - 20)), p.Y));
            if (entry != null) ApplyDragRange(Entries.IndexOf(entry));
        }
    }

    private void ApplyDragRange(int index)
    {
        if (index < 0 || index == _dragLastIndex) return;
        int step = index > _dragLastIndex ? 1 : -1;
        for (int i = _dragLastIndex + step; ; i += step)
        {
            Entries[i].IsSelected = _dragState;
            if (i == index) break;
        }
        _dragLastIndex = index;
        FileListView.ScrollIntoView(Entries[index]);
    }

    private void FileListView_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        FileListView.ReleaseMouseCapture();
    }

    private void FileListView_LostMouseCapture(object sender, MouseEventArgs e) => _dragging = false;

    private void FileListView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        // RMB activates the window without changing the selection (manual §1.5.3).
        Activated?.Invoke(this);
        FileListView.Focus();
        e.Handled = true;
    }

    // =====================================================================
    //  Keyboard
    // =====================================================================

    private FileSystemEntry? FocusedEntry =>
        (Keyboard.FocusedElement as ListViewItem)?.DataContext as FileSystemEntry;

    private void FileListView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Enter when FocusedEntry is { } entry:
                Open(entry);
                e.Handled = true;
                break;
            case Key.Back:
                NavigateParent();
                e.Handled = true;
                break;
            case Key.Space:
                OtherWindowRequested?.Invoke(this);
                e.Handled = true;
                break;
            case Key.Insert when FocusedEntry is { } entry:
                entry.IsSelected = !entry.IsSelected;
                int i = Entries.IndexOf(entry);
                if (i + 1 < Entries.Count) FocusEntry(Entries[i + 1]);
                e.Handled = true;
                break;
            case Key.A when ctrl:
                SelectAll(true);
                e.Handled = true;
                break;
            case Key.I when ctrl:
                InvertSelection();
                e.Handled = true;
                break;
        }
    }

    public void FocusList()
    {
        FileListView.Focus();
        if (Entries.Count > 0 && FocusedEntry == null) FocusEntry(Entries[0]);
    }

    private void FocusEntry(FileSystemEntry entry)
    {
        FileListView.ScrollIntoView(entry);
        if (FileListView.ItemContainerGenerator.ContainerFromItem(entry) is ListViewItem item)
            item.Focus();
    }

    // =====================================================================
    //  Other controls
    // =====================================================================

    private void HeaderBar_Click(object sender, MouseButtonEventArgs e) => Activated?.Invoke(this);

    private void LeftEdge_Click(object sender, MouseButtonEventArgs e)
    {
        if (!IsLeftPane) return;
        EdgeClick(e);
    }

    private void RightEdge_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsLeftPane) return;
        EdgeClick(e);
    }

    private void EdgeClick(MouseButtonEventArgs e)
    {
        Activated?.Invoke(this);
        if (e.ChangedButton == MouseButton.Right) NavigateRoot();
        else NavigateParent();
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
            LoadDirectory(PathTextBox.Text);
            FocusList();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PathTextBox.Text = CurrentPath;
            FocusList();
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
