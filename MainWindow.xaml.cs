using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Opus4Net;

public partial class MainWindow : Window
{
    private readonly CommandEngine _engine;
    private List<DopusButton> _buttons = new();
    private List<DriveButton> _allDrives = new();   // full list (auto + manual)
    private int _drivePage;                         // current page index
    private const int DriveSlotsPerPage = 6;
    private int _buttonRows = 6;
    private int _buttonColumns = 4;
    private readonly string _layoutPath = Path.Combine(AppContext.BaseDirectory, "layout.json");

    private UiTheme _theme = new();

    private readonly string _configPath = Path.Combine(AppContext.BaseDirectory, "buttons.json");
    private readonly string _themePath = Path.Combine(AppContext.BaseDirectory, "theme.json");
    private readonly string _drivesPath = Path.Combine(AppContext.BaseDirectory, "drives.json");

    public MainWindow()
    {
        InitializeComponent();
        _engine = new CommandEngine(this);

        LeftLister.IsLeftPane = true;
        RightLister.IsLeftPane = false;
        LeftLister.UpdateEdgeTooltips();
        RightLister.UpdateEdgeTooltips();

        LeftLister.Activated += OnListerActivated;
        RightLister.Activated += OnListerActivated;
        LeftLister.FileDoubleClicked += path => OpenInternalViewer(path, hexMode: false);
        RightLister.FileDoubleClicked += path => OpenInternalViewer(path, hexMode: false);

        LoadTheme();
        LoadLayout();
        ApplyTheme();

        LeftLister.SetRole(PaneRole.Source);
        RightLister.SetRole(PaneRole.Destination);

        LeftLister.LoadDirectory(@"C:\");
        RightLister.LoadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        LoadOrCreateButtons();
        RefreshDriveList();
        RenderDriveColumn();
        RenderButtonBank();
        StartClock();
        KeyDown += MainWindow_KeyDown;
    }

    private void MainWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5) { _ = _engine.ExecuteAsync("RESCAN"); e.Handled = true; }
        else if (e.Key == Key.F2) { _ = _engine.ExecuteAsync("RENAME"); e.Handled = true; }
        else if (e.Key == Key.Delete) { _ = _engine.ExecuteAsync("DELETE"); e.Handled = true; }
    }

    private void StartClock()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            long memMb = GC.GetTotalMemory(false) / (1024 * 1024);
            TopStatusClock.Text = $"Managed: {memMb} MB   {DateTime.Now:dd-MMM-yyyy HH:mm:ss}";
        };
        timer.Start();
    }

    private void OnListerActivated(DopusLister active)
    {
        if (active == LeftLister)
        {
            LeftLister.SetRole(PaneRole.Source);
            RightLister.SetRole(PaneRole.Destination);
        }
        else
        {
            RightLister.SetRole(PaneRole.Source);
            LeftLister.SetRole(PaneRole.Destination);
        }
        ApplyListerRoles();
    }

    public DopusLister GetSourceLister()
        => LeftLister.Role == PaneRole.Source ? LeftLister : RightLister;

    public DopusLister GetDestinationLister()
        => LeftLister.Role == PaneRole.Destination ? LeftLister : RightLister;

    public void SwapPanes()
    {
        var leftRole = LeftLister.Role;
        LeftLister.SetRole(RightLister.Role);
        RightLister.SetRole(leftRole);
        string leftPath = LeftLister.CurrentPath;
        string rightPath = RightLister.CurrentPath;
        LeftLister.LoadDirectory(rightPath);
        RightLister.LoadDirectory(leftPath);
        ApplyListerRoles();
    }

    // ===================== DRIVE COLUMN (classic Opus left column) =====================

    /// <summary>
    /// Build the full drive list: automatic ready drives + user mappings from drives.json.
    /// </summary>
    public void RefreshDriveList()
    {
        var list = new List<DriveButton>();

        // Automatic drives
        foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady))
        {
            try
            {
                string letter = d.Name.TrimEnd('\\');
                string vol = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.DriveType.ToString() : d.VolumeLabel;
                list.Add(new DriveButton
                {
                    Label = letter,
                    Path = d.RootDirectory.FullName,
                    IsAutomatic = true,
                    BackgroundHex = _theme.DriveButtonBackground,
                    ForegroundHex = _theme.DriveButtonForeground,
                    Tooltip = $"{d.Name} [{vol}]\nFree: {FileSystemEntry.FormatBytes(d.TotalFreeSpace)} / {FileSystemEntry.FormatBytes(d.TotalSize)}\nLMB: go here  •  RMB: next drive page"
                });
            }
            catch { }
        }

        // Manual mappings from drives.json
        if (File.Exists(_drivesPath))
        {
            try
            {
                var manual = JsonSerializer.Deserialize<List<DriveButton>>(File.ReadAllText(_drivesPath)) ?? new();
                foreach (var m in manual.Where(x => !x.IsAutomatic))
                {
                    // Avoid exact path duplicates
                    if (list.Any(a => string.Equals(a.Path, m.Path, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (string.IsNullOrWhiteSpace(m.BackgroundHex))
                        m.BackgroundHex = _theme.DriveButtonBackground;
                    if (string.IsNullOrWhiteSpace(m.ForegroundHex))
                        m.ForegroundHex = _theme.DriveButtonForeground;
                    if (string.IsNullOrWhiteSpace(m.Tooltip))
                        m.Tooltip = $"{m.Label} → {m.Path}\nLMB: go here  •  RMB: next drive page";
                    list.Add(m);
                }
            }
            catch { }
        }

        _allDrives = list;
        if (_drivePage >= PageCount) _drivePage = Math.Max(0, PageCount - 1);
    }

    private int PageCount => Math.Max(1, (int)Math.Ceiling(_allDrives.Count / (double)DriveSlotsPerPage));

    
    private Button MakeBankButton(string content, string bgHex, string fgHex, string? tooltip, bool hasRightFunction = false)
    {
        // Full-size grid so dog-ear sits on the BUTTON corner, not beside the text
        var grid = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        grid.Children.Add(new TextBlock
        {
            Text = content,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            FontWeight = FontWeights.Bold
        });

        if (hasRightFunction)
        {
            // Classic Opus dog-ear: small triangle in the upper-right corner of the button face
            var ear = new System.Windows.Shapes.Polygon
            {
                Points = new PointCollection(new[]
                {
                    new Point(0, 0),
                    new Point(10, 0),
                    new Point(10, 10)
                }),
                Fill = BrushFrom("#1A1A1A"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -1, -1, 0),
                IsHitTestVisible = false,
                ToolTip = "Right-click: secondary function"
            };
            grid.Children.Add(ear);
        }

        return new Button
        {
            Content = grid,
            Style = (Style)FindResource("OpusButton"),
            Background = BrushFrom(bgHex),
            Foreground = BrushFrom(fgHex),
            Margin = new Thickness(1),
            Padding = new Thickness(2, 1, 2, 1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            ToolTip = string.IsNullOrWhiteSpace(tooltip) ? null : tooltip
        };
    }

    public void RenderDriveColumnPublic() => RenderDriveColumn();

    private void RenderDriveColumn()
    {
        DriveColumnGrid.Children.Clear();
        int start = _drivePage * DriveSlotsPerPage;
        var pageItems = _allDrives.Skip(start).Take(DriveSlotsPerPage).ToList();

        for (int i = 0; i < DriveSlotsPerPage; i++)
        {
            if (i < pageItems.Count)
            {
                var drv = pageItems[i];
                var btn = MakeBankButton(
                    drv.Label,
                    string.IsNullOrWhiteSpace(drv.BackgroundHex) ? _theme.DriveButtonBackground : drv.BackgroundHex,
                    string.IsNullOrWhiteSpace(drv.ForegroundHex) ? _theme.DriveButtonForeground : drv.ForegroundHex,
                    drv.Tooltip);
                btn.Tag = drv;
                // LMB → navigate source to this path
                btn.Click += (_, _) =>
                {
                    var src = GetSourceLister();
                    src.LoadDirectory(drv.Path);
                };
                // RMB → next page of drives
                btn.MouseRightButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    NextDrivePage();
                };
                // Double-click → pick background colour for this drive button
                btn.MouseDoubleClick += (_, e) =>
                {
                    e.Handled = true;
                    string? hex = ColorPickerDialog.Pick(this, drv.BackgroundHex);
                    if (hex == null) return;
                    drv.BackgroundHex = hex;
                    if (!drv.IsAutomatic)
                        PersistManualDrives();
                    RenderDriveColumn();
                };
                DriveColumnGrid.Children.Add(btn);
            }
            else
            {
                // Empty slot – still right-clickable to page
                var placeholder = MakeBankButton(" ", _theme.DefaultButtonBackground, _theme.DefaultButtonForeground, "RMB: next drive page");
                placeholder.MouseRightButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    NextDrivePage();
                };
                DriveColumnGrid.Children.Add(placeholder);
            }
        }

        DrivePageLabel.Text = $"{_drivePage + 1}/{PageCount}";
    }

    
    private void PersistManualDrives()
    {
        try
        {
            var manual = _allDrives.Where(d => !d.IsAutomatic).ToList();
            File.WriteAllText(_drivesPath,
                JsonSerializer.Serialize(manual, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void NextDrivePage()
    {
        if (PageCount <= 1) return;
        _drivePage = (_drivePage + 1) % PageCount;
        RenderDriveColumn();
    }

    private void EditDrives_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new DriveEditorWindow(_allDrives.Where(d => !d.IsAutomatic).ToList()) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                File.WriteAllText(_drivesPath,
                    JsonSerializer.Serialize(dlg.ResultManualDrives,
                        new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not save drives.json:\n{ex.Message}", "WinOpus");
            }
            RefreshDriveList();
            RenderDriveColumn();
        }
        else
        {
            // Still refresh automatic in case user wants latest
            RefreshDriveList();
            RenderDriveColumn();
        }
    }

    // ===================== THEME =====================

    private void LoadTheme()
    {
        if (File.Exists(_themePath))
        {
            try
            {
                _theme = JsonSerializer.Deserialize<UiTheme>(File.ReadAllText(_themePath)) ?? new UiTheme();
                // Migrate old default where Destination was bright orange (looked "focused")
                // Old builds used blue=Source, orange=Dest; orange looked focused. Force correct roles.
                if (string.Equals(_theme.DestHeader, "#FF8800", StringComparison.OrdinalIgnoreCase))
                {
                    _theme.SourceHeader = "#FF8800";
                    _theme.DestHeader = "#446688";
                    try { SaveTheme(); } catch { }
                }
                return;
            }
            catch { }
        }
        _theme = new UiTheme();
    }

    private void SaveTheme()
    {
        try
        {
            File.WriteAllText(_themePath,
                JsonSerializer.Serialize(_theme, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save theme.json:\n{ex.Message}", "WinOpus");
        }
    }

    
    private void LoadLayout()
    {
        try
        {
            if (File.Exists(_layoutPath))
            {
                var l = JsonSerializer.Deserialize<LayoutSettings>(File.ReadAllText(_layoutPath));
                if (l != null)
                {
                    _buttonRows = Math.Clamp(l.ButtonRows, 1, 12);
                    _buttonColumns = Math.Clamp(l.ButtonColumns, 1, 12);
                }
            }
        }
        catch { }
        ApplyButtonGridSize();
    }

    private void SaveLayout()
    {
        try
        {
            File.WriteAllText(_layoutPath, JsonSerializer.Serialize(
                new LayoutSettings { ButtonRows = _buttonRows, ButtonColumns = _buttonColumns },
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void ApplyButtonGridSize()
    {
        _buttonRows = Math.Clamp(_buttonRows, 1, 12);
        _buttonColumns = Math.Clamp(_buttonColumns, 1, 12);
        ButtonBankGrid.Rows = _buttonRows;
        ButtonBankGrid.Columns = _buttonColumns;
        // Drive column always 6 slots (classic bank page); height tracks full bank
        DriveColumnGrid.Rows = DriveSlotsPerPage;
        DriveColumnGrid.Columns = 1;
    }

    private int ButtonSlotCount => Math.Max(1, _buttonRows * _buttonColumns);

    private void MenuLayout_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new LayoutDialog(_buttonRows, _buttonColumns) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        int newRows = dlg.ResultRows;
        int newCols = dlg.ResultColumns;
        int newCount = newRows * newCols;
        int oldCount = ButtonSlotCount;

        if (newCount < _buttons.Count)
        {
            int lose = _buttons.Count - newCount;
            var res = MessageBox.Show(
                $"Reducing the grid from {_buttonRows}×{_buttonColumns} ({oldCount} slots) to {newRows}×{newCols} ({newCount} slots)\\n" +
                $"will drop the last {lose} button definition(s).\\n\\n" +
                "Yes = keep the first buttons and truncate\\n" +
                "No = cancel",
                "WinOpus — Resize button bank",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;
            _buttons = _buttons.Take(newCount).ToList();
            SaveButtons();
        }
        else
        {
            while (_buttons.Count < newCount)
                _buttons.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });
        }

        _buttonRows = newRows;
        _buttonColumns = newCols;
        SaveLayout();
        ApplyButtonGridSize();
        RenderButtonBank();
    }

    public void ApplyTheme()
    {
        try
        {
            Background = BrushFrom(_theme.WindowBackground);
            TopBar.Background = BrushFrom(_theme.TopBarBackground);
            TopTitle.Foreground = BrushFrom(_theme.TopBarForeground);
            TopStatusClock.Foreground = BrushFrom(_theme.TopBarForeground);
            ButtonBankBorder.Background = BrushFrom(_theme.ButtonBankBackground);
            LeftLister.ApplyTheme(_theme);
            RightLister.ApplyTheme(_theme);
            ApplyListerRoles();
        }
        catch { }
    }

    private void ApplyListerRoles()
    {
        LeftLister.ApplyRoleColors(_theme);
        RightLister.ApplyRoleColors(_theme);
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ThemeDialog(_theme) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _theme = dlg.ResultTheme;
            SaveTheme();
            ApplyTheme();
            RefreshDriveList();
            RenderDriveColumn();
            RenderButtonBank();
        }
    }

    // ===================== FUNCTION BUTTONS =====================

    private void LoadOrCreateButtons()
    {
        if (File.Exists(_configPath))
        {
            try
            {
                _buttons = JsonSerializer.Deserialize<List<DopusButton>>(File.ReadAllText(_configPath)) ?? new();
                if (_buttons.Count > 0) return;
            }
            catch { }
        }
        _buttons = CreateDefaultButtons();
        SaveButtons();
    }

    private static List<DopusButton> CreateDefaultButtons()
    {
        // Default 6×4 = 24 function buttons (drive column is separate). RMB secondaries from classic defaults.
        var list = new List<DopusButton>
        {
            new() { Label = "All", LeftCommand = "SELECTALL", RightCommand = "INVERT", BackgroundHex = "#99AA99", Tooltip = "LMB Select All  •  RMB Invert (Toggle)" },
            new() { Label = "None", LeftCommand = "NONE", RightCommand = "SELECTALL", BackgroundHex = "#99AA99" },
            new() { Label = "Invert", LeftCommand = "INVERT", BackgroundHex = "#99AA99" },
            new() { Label = "Copy", LeftCommand = "COPY", RightCommand = "COPYAS", BackgroundHex = "#88AACC", Tooltip = "LMB Copy  •  RMB Copy As" },
            new() { Label = "Move", LeftCommand = "MOVE", RightCommand = "MOVEAS", BackgroundHex = "#88AACC" },
            new() { Label = "Delete", LeftCommand = "DELETE", BackgroundHex = "#CC7777" },

            new() { Label = "Rename", LeftCommand = "RENAME", BackgroundHex = "#CCAA88" },
            new() { Label = "MakeDir", LeftCommand = "MAKEDIR", LeftArgs = "{Rs\"New Directory Name\"}", BackgroundHex = "#AAAAAA" },
            new() { Label = "Parent", LeftCommand = "PARENT", RightCommand = "ROOT", BackgroundHex = "#AAAAAA" },
            new() { Label = "Root", LeftCommand = "ROOT", RightCommand = "DRIVES", BackgroundHex = "#AAAAAA" },
            new() { Label = "Drives", LeftCommand = "DRIVES", BackgroundHex = "#AAAAAA" },
            new() { Label = "Rescan", LeftCommand = "RESCAN", BackgroundHex = "#AAAAAA" },

            new() { Label = "Swap", LeftCommand = "SWAP", BackgroundHex = "#BBAA88", Tooltip = "Swap Source ↔ Destination" },
            new() { Label = "Read", LeftCommand = "READ", RightCommand = "HEXREAD", BackgroundHex = "#99BB99" },
            new() { Label = "Hex", LeftCommand = "HEXREAD", RightCommand = "READ", BackgroundHex = "#99BB99" },
            new() { Label = "CMD", LeftCommand = "cmd.exe", LeftArgs = "/k cd /d \"{s}\"", LeftIsExternal = true, BackgroundHex = "#BBBB88" },
            new() { Label = "PowerShell", LeftCommand = "powershell.exe", LeftArgs = "-NoExit -Command \"Set-Location -LiteralPath '{s}'\"", LeftIsExternal = true, BackgroundHex = "#BBBB88" },
            new() { Label = "Notepad", LeftCommand = "notepad.exe", LeftArgs = "{f}", LeftIsExternal = true, BackgroundHex = "#BBBB88" },

            new() { Label = "Explorer", LeftCommand = "explorer.exe", LeftArgs = "\"{s}\"", LeftIsExternal = true, BackgroundHex = "#BBBB88" },
            new() { Label = "Edit", LeftCommand = "notepad.exe", LeftArgs = "{f}", LeftIsExternal = true, BackgroundHex = "#BBBB88" },
        };
        while (list.Count < 24)
            list.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });
        return list;
    }

    private void SaveButtons()
    {
        try
        {
            File.WriteAllText(_configPath,
                JsonSerializer.Serialize(_buttons, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save buttons.json:\n{ex.Message}", "WinOpus");
        }
    }

    private static string BuildCommand(DopusButton b, bool right)
    {
        string cmd = right ? b.RightCommand : b.LeftCommand;
        string args = right ? b.RightArgs : b.LeftArgs;
        bool isExt = right ? b.RightIsExternal : b.LeftIsExternal;
        bool isSeq = right ? b.RightIsSequence : b.LeftIsSequence;

        if (string.IsNullOrWhiteSpace(cmd) && string.IsNullOrWhiteSpace(args)) return "";
        if (!string.IsNullOrWhiteSpace(cmd) && string.IsNullOrWhiteSpace(args))
            return cmd.Trim();

        if (isSeq && !string.IsNullOrWhiteSpace(args))
        {
            if (!string.IsNullOrWhiteSpace(cmd) && !isExt && !args.Contains('\n') && !args.Contains("||"))
                return $"{cmd} {args}".Trim();
            if (!string.IsNullOrWhiteSpace(cmd) && isExt)
            {
                string prog = cmd.Trim();
                if (prog.Contains(' ') && !prog.StartsWith('"')) prog = $"\"{prog}\"";
                return $"{prog} {args}".Trim();
            }
            return string.IsNullOrWhiteSpace(args) ? cmd : args;
        }

        if (string.IsNullOrWhiteSpace(cmd)) return args.Trim();
        if (string.IsNullOrWhiteSpace(args)) return cmd.Trim();

        string p = cmd.Trim();
        if (isExt && p.Contains(' ') && !p.StartsWith('"'))
            p = $"\"{p}\"";
        return $"{p} {args.Trim()}";
    }

    private void RenderButtonBank()
    {
        ButtonBankGrid.Children.Clear();
        ApplyButtonGridSize();
        int slots = ButtonSlotCount;
        while (_buttons.Count < slots)
            _buttons.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });

        for (int i = 0; i < slots; i++)
        {
            var btnData = _buttons[i];
            int index = i;

            string bg = string.IsNullOrWhiteSpace(btnData.BackgroundHex)
                ? _theme.DefaultButtonBackground : btnData.BackgroundHex;
            string fg = string.IsNullOrWhiteSpace(btnData.ForegroundHex)
                ? _theme.DefaultButtonForeground : btnData.ForegroundHex;

            bool hasRight = !string.IsNullOrWhiteSpace(btnData.RightCommand) || !string.IsNullOrWhiteSpace(btnData.RightArgs);
            var btn = MakeBankButton(
                string.IsNullOrEmpty(btnData.Label) ? " " : btnData.Label,
                bg, fg, BuildTooltip(btnData), hasRight);

            btn.Click += async (_, _) =>
            {
                string full = BuildCommand(btnData, right: false);
                if (!string.IsNullOrWhiteSpace(full))
                    await _engine.ExecuteAsync(full);
            };

            btn.MouseRightButtonUp += async (_, e) =>
            {
                e.Handled = true;
                string full = BuildCommand(btnData, right: true);
                if (!string.IsNullOrWhiteSpace(full))
                    await _engine.ExecuteAsync(full);
            };

            // No double-click edit — configuration is via Project menu / Configure (classic style)
            ButtonBankGrid.Children.Add(btn);
        }
    }

    private static string BuildTooltip(DopusButton b)
    {
        if (!string.IsNullOrEmpty(b.Tooltip)) return b.Tooltip;
        var sb = new StringBuilder();
        string left = BuildCommand(b, false);
        string right = BuildCommand(b, true);
        if (!string.IsNullOrEmpty(left)) sb.AppendLine($"LMB: {left.Replace("\n", " | ")}");
        if (!string.IsNullOrEmpty(right)) sb.Append($"RMB: {right.Replace("\n", " | ")}");
        return sb.ToString().Trim();
    }

    private void EditButtons_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _buttons ??= new List<DopusButton>();
            while (_buttons.Count < ButtonSlotCount)
                _buttons.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });
            if (_buttons.Count > ButtonSlotCount)
                _buttons = _buttons.Take(ButtonSlotCount).ToList();

            var editor = new ButtonEditorWindow(_buttons) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                _buttons = editor.ResultButtons ?? _buttons;
                while (_buttons.Count < ButtonSlotCount)
                    _buttons.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });
                if (_buttons.Count > ButtonSlotCount)
                    _buttons = _buttons.Take(ButtonSlotCount).ToList();
                SaveButtons();
                RenderButtonBank();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Edit Buttons failed:\n" + ex.Message + "\n\n" + ex.InnerException?.Message, "WinOpus");
        }
    }

    private void EditSingleButton(int index)
    {
        try
        {
            if (index < 0 || index >= _buttons.Count) return;
            var editor = new ButtonEditorWindow(_buttons, focusIndex: index) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                _buttons = editor.ResultButtons ?? _buttons;
                while (_buttons.Count < ButtonSlotCount)
                    _buttons.Add(new DopusButton { Label = "", BackgroundHex = "#999999" });
                if (_buttons.Count > ButtonSlotCount)
                    _buttons = _buttons.Take(ButtonSlotCount).ToList();
                SaveButtons();
                RenderButtonBank();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Edit Button failed:\n" + ex.Message, "WinOpus");
        }
    }

    private void ReloadButtons_Click(object sender, RoutedEventArgs e)
    {
        LoadOrCreateButtons();
        RefreshDriveList();
        RenderDriveColumn();
        RenderButtonBank();
        LeftLister.RefreshDriveStrip();
        RightLister.RefreshDriveStrip();
    }

    
    
    public void OpenButtonEditor() => EditButtons_Click(this, new RoutedEventArgs());
    public void OpenDriveEditor() => EditDrives_Click(this, new RoutedEventArgs());
    public void OpenThemeEditor() => Theme_Click(this, new RoutedEventArgs());
    public void ReloadConfiguration() => ReloadButtons_Click(this, new RoutedEventArgs());

// ---------- Menus (classic Project / Function style) ----------
    private void MenuConfigure_Click(object sender, RoutedEventArgs e)
    {
        var hub = new ConfigureHubWindow { Owner = this };
        hub.ShowDialog();
        // Hub may have opened editors; refresh UI
        RefreshDriveList();
        RenderDriveColumn();
        RenderButtonBank();
        ApplyTheme();
    }

    private void MenuAbout_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "WinOpus\n\nA dual-pane file manager for Windows.\nInspired by classic Amiga dual-pane directory tools.\n\nNot affiliated with GPSoftware or Directory Opus.",
            "About WinOpus", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuRescan_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("RESCAN");
    private void MenuSwap_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("SWAP");
    private void MenuSelectAll_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("SELECTALL");
    private void MenuNone_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("NONE");
    private void MenuInvert_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("INVERT");

public void OpenInternalViewer(string filePath, bool hexMode)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            string content;

            if (hexMode)
            {
                var sb = new StringBuilder();
                int max = Math.Min(bytes.Length, 128 * 1024);
                for (int i = 0; i < max; i += 16)
                {
                    sb.Append($"{i:X8}: ");
                    for (int j = 0; j < 16; j++)
                        sb.Append(i + j < max ? $"{bytes[i + j]:X2} " : "   ");
                    sb.Append(" | ");
                    for (int j = 0; j < 16 && i + j < max; j++)
                    {
                        byte b = bytes[i + j];
                        sb.Append(b >= 32 && b <= 126 ? (char)b : '.');
                    }
                    sb.AppendLine();
                }
                if (bytes.Length > max)
                    sb.AppendLine($"\n… truncated ({bytes.Length:N0} bytes total)");
                content = sb.ToString();
            }
            else
            {
                content = Encoding.UTF8.GetString(bytes);
                if (content.Contains('\0'))
                    content = Encoding.Default.GetString(bytes);
            }

            var viewer = new Window
            {
                Title = $"WinOpus Viewer — {Path.GetFileName(filePath)}  ({(hexMode ? "HEX" : "TEXT")})",
                Width = 860,
                Height = 620,
                Background = Brushes.Black,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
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
            viewer.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not read file:\n{ex.Message}", "WinOpus Reader");
        }
    }
}
