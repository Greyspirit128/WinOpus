using System.ComponentModel;
using System.Diagnostics;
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
    private List<DriveButton> _allDrives = new();   // what the drive column shows (auto + manual)
    private List<DriveButton> _driveFile = new();   // drives.json: manual mappings + colour overrides
    private int _drivePage;
    /// <summary>The drive column has one slot per bank row, as in DOpus 4.</summary>
    private int DriveSlotsPerPage => Math.Max(1, Settings.ButtonRows);

    private UiTheme _theme = new();
    public LayoutSettings Settings { get; private set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _configPath = Path.Combine(AppContext.BaseDirectory, "buttons.json");
    private readonly string _themePath = Path.Combine(AppContext.BaseDirectory, "theme.json");
    private readonly string _drivesPath = Path.Combine(AppContext.BaseDirectory, "drives.json");
    private readonly string _layoutPath = Path.Combine(AppContext.BaseDirectory, "layout.json");

    public MainWindow()
    {
        InitializeComponent();
        _engine = new CommandEngine(this);

        LeftLister.IsLeftPane = true;
        RightLister.IsLeftPane = false;
        LeftLister.UpdateEdgeTooltips();
        RightLister.UpdateEdgeTooltips();

        foreach (var lister in new[] { LeftLister, RightLister })
        {
            lister.Activated += OnListerActivated;
            lister.FileOpened += (_, entry) => OpenFile(entry);
            lister.OtherWindowRequested += _ => ActivateOtherWindow();
        }

        LoadTheme();
        LoadLayout();
        ApplyTheme();

        LeftLister.SetRole(PaneRole.Source);
        RightLister.SetRole(PaneRole.Destination);

        LoadOrCreateButtons();
        RenderButtonBank();
        RenderDriveColumn();
        StartClock();
        KeyDown += MainWindow_KeyDown;

        Loaded += async (_, _) =>
        {
            await Task.WhenAll(
                LeftLister.LoadDirectoryAsync(@"C:\"),
                RightLister.LoadDirectoryAsync(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                RefreshDrivesAsync());
            LeftLister.FocusList();
        };
    }

    // ===================== Keyboard =====================

    private void MainWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // typing in a directory field or editor box
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        switch (e.Key)
        {
            case Key.F5:
                _ = _engine.ExecuteAsync("RESCAN");
                e.Handled = true;
                break;
            case Key.F2:
                _ = _engine.ExecuteAsync("RENAME");
                e.Handled = true;
                break;
            case Key.Delete:
                if (shift)
                {
                    var src = GetSourceLister();
                    _ = _engine.DeleteAsync(src, GetDestinationLister(), src.GetSelectedEntries().ToList(), permanent: true);
                }
                else _ = _engine.ExecuteAsync("DELETE");
                e.Handled = true;
                break;
        }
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

    /// <summary>Disables the windows and buttons while a file operation runs.</summary>
    public void SetBusy(bool busy)
    {
        MainMenu.IsEnabled = !busy;
        ListersGrid.IsEnabled = !busy;
        ButtonBankBorder.IsEnabled = !busy;
        Cursor = busy ? Cursors.AppStarting : null;
        if (!busy) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => GetSourceLister().FocusList());
    }

    // ===================== Listers =====================

    private void OnListerActivated(DopusLister active)
    {
        if (active.Role == PaneRole.Source) return;
        var other = active == LeftLister ? RightLister : LeftLister;
        active.SetRole(PaneRole.Source);
        other.SetRole(PaneRole.Destination);
    }

    public DopusLister GetSourceLister()
        => LeftLister.Role == PaneRole.Source ? LeftLister : RightLister;

    public DopusLister GetDestinationLister()
        => LeftLister.Role == PaneRole.Source ? RightLister : LeftLister;

    /// <summary>Space / OtherWindow: make the destination window the active one.</summary>
    public void ActivateOtherWindow()
    {
        var other = GetDestinationLister();
        OnListerActivated(other);
        other.FocusList();
    }

    /// <summary>SwapWindow: exchange the contents of the two windows (the active side stays active).</summary>
    public async Task SwapPanesAsync()
    {
        string left = LeftLister.CurrentPath, right = RightLister.CurrentPath;
        await Task.WhenAll(LeftLister.LoadDirectoryAsync(right), RightLister.LoadDirectoryAsync(left));
    }

    /// <summary>Double-click / Enter on a file.</summary>
    private void OpenFile(FileSystemEntry entry)
    {
        if (TextViewer.IsTextFile(entry.FullPath))
        {
            TextViewer.Open(this, entry.FullPath, TextViewer.Mode.Smart);
            return;
        }
        try
        {
            var src = GetSourceLister();
            var psi = new ProcessStartInfo(entry.FullPath) { UseShellExecute = true };
            if (!src.IsShowingDrives) psi.WorkingDirectory = src.CurrentPath;
            Process.Start(psi)?.Dispose();
        }
        catch (Win32Exception)
        {
            // No program associated with this type: read it ourselves.
            TextViewer.Open(this, entry.FullPath, TextViewer.Mode.Smart);
        }
    }

    // ===================== Drive column =====================

    /// <summary>Re-detects drives on a worker thread (a dead network drive can take seconds).</summary>
    public async Task RefreshDrivesAsync()
    {
        var detected = await Task.Run(() =>
        {
            var list = new List<(string Letter, string Root, string Volume, long Free, long Total)>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string vol = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.DriveType.ToString() : d.VolumeLabel;
                    list.Add((d.Name.TrimEnd('\\'), d.RootDirectory.FullName, vol, d.AvailableFreeSpace, d.TotalSize));
                }
                catch { }
            }
            return list;
        });

        LoadDriveFile();
        var result = new List<DriveButton>();
        foreach (var (letter, root, vol, free, total) in detected)
        {
            var over = _driveFile.FirstOrDefault(x => x.IsAutomatic && string.Equals(x.Label, letter, StringComparison.OrdinalIgnoreCase));
            result.Add(new DriveButton
            {
                Label = letter,
                Path = root,
                IsAutomatic = true,
                BackgroundHex = over?.BackgroundHex ?? "",
                ForegroundHex = over?.ForegroundHex ?? "",
                Tooltip = $"{letter} [{vol}]\nFree: {FileSystemEntry.FormatBytes(free)} / {FileSystemEntry.FormatBytes(total)}\nLMB: go here  •  RMB: next drive page  •  double-click: colour"
            });
        }
        foreach (var m in _driveFile.Where(x => !x.IsAutomatic))
        {
            if (result.Any(a => string.Equals(a.Path, m.Path, StringComparison.OrdinalIgnoreCase))) continue;
            if (string.IsNullOrWhiteSpace(m.Tooltip))
                m.Tooltip = $"{m.Label} → {m.Path}\nLMB: go here  •  RMB: next drive page";
            result.Add(m);
        }

        _allDrives = result;
        if (_drivePage >= PageCount) _drivePage = Math.Max(0, PageCount - 1);
        RenderDriveColumn();
    }

    private void LoadDriveFile()
    {
        _driveFile = new List<DriveButton>();
        if (!File.Exists(_drivesPath)) return;
        try { _driveFile = JsonSerializer.Deserialize<List<DriveButton>>(File.ReadAllText(_drivesPath)) ?? new(); }
        catch { }
    }

    private void SaveDriveFile()
    {
        try { File.WriteAllText(_drivesPath, JsonSerializer.Serialize(_driveFile, JsonOpts)); }
        catch (Exception ex) { MessageBox.Show(this, $"Could not save drives.json:\n{ex.Message}", "WinOpus"); }
    }

    private int PageCount => Math.Max(1, (int)Math.Ceiling(_allDrives.Count / (double)DriveSlotsPerPage));

    /// <summary>
    /// A DOpus 4 bank button: flat colour, thin bevel, bold label. Buttons with a right-mouse
    /// function get the folded corner ("dog-ear") in the top right.
    /// </summary>
    private Button MakeBankButton(string content, string bgHex, string fgHex, string? tooltip,
                                  bool hasRightFunction = false, bool driveButton = false)
    {
        var grid = new Grid();
        grid.Children.Add(new TextBlock
        {
            Text = content,
            HorizontalAlignment = driveButton ? HorizontalAlignment.Right : HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = driveButton ? new Thickness(0, 0, 6, 0) : new Thickness(2, 0, 2, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        if (hasRightFunction)
        {
            // The corner is cut away (shows the bank colour) and folded over (light triangle),
            // drawn over the bevel corner.
            const double ear = 6;
            var corner = new Canvas
            {
                Width = ear,
                Height = ear,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -1, -1, 0),
                IsHitTestVisible = false
            };
            corner.Children.Add(new System.Windows.Shapes.Polygon
            {
                Points = new PointCollection { new Point(0, 0), new Point(ear, 0), new Point(ear, ear) },
                Fill = BrushFrom(_theme.ButtonBankBackground)
            });
            corner.Children.Add(new System.Windows.Shapes.Polygon
            {
                Points = new PointCollection { new Point(0, 0), new Point(0, ear), new Point(ear, ear) },
                Fill = BrushFrom(_theme.BevelLight),
                Stroke = BrushFrom(_theme.BevelDark),
                StrokeThickness = 1
            });
            grid.Children.Add(corner);
        }

        return new Button
        {
            Content = grid,
            Style = (Style)FindResource("BankButton"),
            Background = BrushFrom(bgHex),
            Foreground = BrushFrom(fgHex),
            FontFamily = new FontFamily(string.IsNullOrWhiteSpace(_theme.ButtonFont) ? "Consolas" : _theme.ButtonFont),
            FontSize = Math.Clamp(_theme.ButtonFontSize, 6, 40),
            ToolTip = string.IsNullOrWhiteSpace(tooltip) ? null : tooltip
        };
    }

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
                    drv.Tooltip, driveButton: true);
                btn.Click += (_, _) => GetSourceLister().LoadDirectory(drv.Path);
                btn.MouseRightButtonUp += (_, e) => { e.Handled = true; NextDrivePage(); };
                btn.MouseDoubleClick += (_, e) =>
                {
                    e.Handled = true;
                    string current = string.IsNullOrWhiteSpace(drv.BackgroundHex) ? _theme.DriveButtonBackground : drv.BackgroundHex;
                    string? hex = ColorPickerDialog.Pick(this, current);
                    if (hex == null) return;
                    drv.BackgroundHex = hex;
                    if (drv.IsAutomatic)
                    {
                        // Remember the colour for this drive letter.
                        _driveFile.RemoveAll(x => x.IsAutomatic && string.Equals(x.Label, drv.Label, StringComparison.OrdinalIgnoreCase));
                        _driveFile.Add(new DriveButton { Label = drv.Label, Path = drv.Path, IsAutomatic = true, BackgroundHex = hex, ForegroundHex = drv.ForegroundHex });
                    }
                    SaveDriveFile();
                    RenderDriveColumn();
                };
                DriveColumnGrid.Children.Add(btn);
            }
            else
            {
                var placeholder = MakeBankButton(" ", _theme.DriveButtonBackground, _theme.DriveButtonForeground,
                    PageCount > 1 ? $"Drive page {_drivePage + 1}/{PageCount}  •  RMB: next page" : null, driveButton: true);
                placeholder.MouseRightButtonUp += (_, e) => { e.Handled = true; NextDrivePage(); };
                DriveColumnGrid.Children.Add(placeholder);
            }
        }

        DriveColumnGrid.ToolTip = PageCount > 1 ? $"Drive page {_drivePage + 1}/{PageCount}  •  RMB: next page" : null;
    }

    public void NextDrivePage()
    {
        if (PageCount <= 1) return;
        _drivePage = (_drivePage + 1) % PageCount;
        RenderDriveColumn();
    }

    private async void EditDrives_Click(object sender, RoutedEventArgs e)
    {
        LoadDriveFile();
        var dlg = new DriveEditorWindow(_driveFile.Where(d => !d.IsAutomatic).ToList()) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            // Keep the colour overrides for detected drives; replace the manual mappings.
            _driveFile = _driveFile.Where(d => d.IsAutomatic).Concat(dlg.ResultManualDrives).ToList();
            SaveDriveFile();
        }
        await RefreshDrivesAsync();
    }

    // ===================== Theme =====================

    private void LoadTheme()
    {
        _theme = new UiTheme();
        if (!File.Exists(_themePath)) return;
        try
        {
            string json = File.ReadAllText(_themePath);
            _theme = JsonSerializer.Deserialize<UiTheme>(json) ?? new UiTheme();
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty(nameof(UiTheme.ThemeVersion), out _))
            {
                // One-time migration of very early builds, where Destination was the bright
                // colour and looked like the active window.
                if (string.Equals(_theme.DestHeader, "#FF8800", StringComparison.OrdinalIgnoreCase))
                {
                    _theme.SourceHeader = "#FF8800";
                    _theme.DestHeader = "#446688";
                }
                SaveTheme();
            }
        }
        catch { _theme = new UiTheme(); }
    }

    private void SaveTheme()
    {
        try { File.WriteAllText(_themePath, JsonSerializer.Serialize(_theme, JsonOpts)); }
        catch (Exception ex) { MessageBox.Show(this, $"Could not save theme.json:\n{ex.Message}", "WinOpus"); }
    }

    public void ApplyTheme()
    {
        Background = BrushFrom(_theme.WindowBackground);
        TopBar.Background = BrushFrom(_theme.TopBarBackground);
        TopTitle.Foreground = BrushFrom(_theme.TopBarForeground);
        TopStatusClock.Foreground = BrushFrom(_theme.TopBarForeground);
        ButtonBankBorder.Background = BrushFrom(_theme.ButtonBankBackground);
        DriveColumnBorder.Background = BrushFrom(_theme.DriveStripBackground);
        Application.Current.Resources["BevelLight"] = BrushFrom(_theme.BevelLight);
        Application.Current.Resources["BevelDark"] = BrushFrom(_theme.BevelDark);
        LeftLister.ApplyTheme(_theme);
        RightLister.ApplyTheme(_theme);
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ThemeDialog(_theme) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _theme = dlg.ResultTheme;
        SaveTheme();
        ApplyTheme();
        RenderDriveColumn();
        RenderButtonBank();
    }

    // ===================== Layout / options =====================

    private void LoadLayout()
    {
        try
        {
            if (File.Exists(_layoutPath))
                Settings = JsonSerializer.Deserialize<LayoutSettings>(File.ReadAllText(_layoutPath)) ?? new();
        }
        catch { Settings = new(); }
        Settings.ButtonRows = Math.Clamp(Settings.ButtonRows, 1, 12);
        Settings.ButtonColumns = Math.Clamp(Settings.ButtonColumns, 1, 12);
        ApplyButtonGridSize();
    }

    private void SaveLayout()
    {
        try { File.WriteAllText(_layoutPath, JsonSerializer.Serialize(Settings, JsonOpts)); }
        catch (Exception ex) { MessageBox.Show(this, $"Could not save layout.json:\n{ex.Message}", "WinOpus"); }
    }

    private void ApplyButtonGridSize()
    {
        Settings.ButtonHeight = Math.Clamp(Settings.ButtonHeight, 14, 48);
        ButtonBankGrid.Rows = Settings.ButtonRows;
        ButtonBankGrid.Columns = Settings.ButtonColumns;
        DriveColumnGrid.Rows = DriveSlotsPerPage;
        DriveColumnGrid.Columns = 1;
        // Fixed row height; the drive column is exactly one button column wide.
        double height = Settings.ButtonRows * Settings.ButtonHeight;
        ButtonBankGrid.Height = height;
        DriveColumnGrid.Height = height;
        DriveColDef.Width = new GridLength(1, GridUnitType.Star);
        BankColDef.Width = new GridLength(Settings.ButtonColumns, GridUnitType.Star);
    }

    private int ButtonSlotCount => Math.Max(1, Settings.ButtonRows * Settings.ButtonColumns);

    private static bool IsBlank(DopusButton b) =>
        string.IsNullOrWhiteSpace(b.Label) && string.IsNullOrWhiteSpace(b.LeftCommand) && string.IsNullOrWhiteSpace(b.LeftArgs)
        && string.IsNullOrWhiteSpace(b.RightCommand) && string.IsNullOrWhiteSpace(b.RightArgs);

    public void OpenOptions()
    {
        var dlg = new LayoutDialog(Settings) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var newSettings = dlg.Result;

        int newCount = newSettings.ButtonRows * newSettings.ButtonColumns;
        int lost = _buttons.Skip(newCount).Count(b => !IsBlank(b));
        if (lost > 0)
        {
            var res = MessageBox.Show(this,
                $"Reducing the bank from {Settings.ButtonRows}×{Settings.ButtonColumns} to {newSettings.ButtonRows}×{newSettings.ButtonColumns} " +
                $"removes {lost} defined button{(lost == 1 ? "" : "s")} at the end of the bank.\n\nContinue?",
                "WinOpus — Resize button bank", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;
        }
        if (_buttons.Count > newCount)
        {
            _buttons = _buttons.Take(newCount).ToList();
            SaveButtons();
        }

        Settings = newSettings;
        SaveLayout();
        ApplyButtonGridSize();
        _drivePage = 0;
        RenderDriveColumn();
        RenderButtonBank();
    }

    private void MenuOptions_Click(object sender, RoutedEventArgs e) => OpenOptions();

    /// <summary>Replace the bank, layout and colours with the Directory Opus 4 defaults (backing up first).</summary>
    private async void MenuClassicLook_Click(object sender, RoutedEventArgs e)
    {
        int choice = ChoiceDialog.Show(this, "Classic DOpus 4 look",
            "Switch to the Directory Opus 4 bank (7 × 6, colour-grouped columns) and the Amiga colours?\n\n" +
            "Your current buttons.json and theme.json are copied to .bak files first.",
            "Bank + colours", "Colours only", "Cancel");
        if (choice is < 0 or 2) return;

        Backup(_themePath);
        _theme = ThemeDialog.Amiga();
        SaveTheme();
        ApplyTheme();

        if (choice == 0)
        {
            Backup(_configPath);
            _buttons = DefaultButtons.Create();
            SaveButtons();
            Settings.ButtonRows = DefaultButtons.Rows;
            Settings.ButtonColumns = DefaultButtons.Columns;
            Settings.ButtonHeight = 18;
            SaveLayout();
            ApplyButtonGridSize();
        }
        _drivePage = 0;
        RenderButtonBank();
        await RefreshDrivesAsync();

        static void Backup(string path)
        {
            try { if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true); } catch { }
        }
    }

    // ===================== Function buttons =====================

    private void LoadOrCreateButtons()
    {
        if (File.Exists(_configPath))
        {
            try
            {
                _buttons = JsonSerializer.Deserialize<List<DopusButton>>(File.ReadAllText(_configPath)) ?? new();
                if (_buttons.Count > 0) return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"buttons.json could not be read and the default buttons will be used:\n{ex.Message}", "WinOpus");
            }
        }
        _buttons = DefaultButtons.Create();
        SaveButtons();
        if (!File.Exists(_layoutPath))
        {
            // First run: the default bank is laid out for 7 × 6, like DOpus 4.
            Settings.ButtonRows = DefaultButtons.Rows;
            Settings.ButtonColumns = DefaultButtons.Columns;
            SaveLayout();
            ApplyButtonGridSize();
        }
    }

    private void SaveButtons()
    {
        try { File.WriteAllText(_configPath, JsonSerializer.Serialize(_buttons, JsonOpts)); }
        catch (Exception ex) { MessageBox.Show(this, $"Could not save buttons.json:\n{ex.Message}", "WinOpus"); }
    }

    /// <summary>
    /// Turns a button side into the steps the engine runs.
    /// External: "program arguments" (argument lines are joined).
    /// Internal: "COMMAND arguments"; if the arguments have several lines, the command (if any)
    /// is the first step and each line is a further step.
    /// </summary>
    public static (string Commands, FunctionFlags Flags, bool SplitPipes) BuildFunction(DopusButton b, bool right)
    {
        string cmd = (right ? b.RightCommand : b.LeftCommand)?.Trim() ?? "";
        string args = (right ? b.RightArgs : b.LeftArgs) ?? "";
        bool isExt = right ? b.RightIsExternal : b.LeftIsExternal;
        bool split = right ? b.RightIsSequence : b.LeftIsSequence;
        var flags = right ? b.RightFlags : b.LeftFlags;
        args = args.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

        if (cmd.Length == 0 && args.Length == 0) return ("", flags, split);

        if (isExt && cmd.Length > 0)
        {
            string prog = cmd.Contains(' ') && !cmd.StartsWith('"') ? $"\"{cmd}\"" : cmd;
            string oneLine = string.Join(" ", args.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
            return ($"{prog} {oneLine}".Trim(), flags, split);
        }

        if (args.Contains('\n'))
        {
            var steps = new List<string>();
            if (cmd.Length > 0) steps.Add(cmd);
            steps.AddRange(args.Split('\n'));
            return (string.Join("\n", steps), flags, split);
        }
        return ($"{cmd} {args}".Trim(), flags, split);
    }

    private void RenderButtonBank()
    {
        ButtonBankGrid.Children.Clear();
        ApplyButtonGridSize();
        int slots = ButtonSlotCount;
        while (_buttons.Count < slots) _buttons.Add(new DopusButton());

        for (int i = 0; i < slots; i++)
        {
            var btnData = _buttons[i];
            string bg = string.IsNullOrWhiteSpace(btnData.BackgroundHex) ? _theme.DefaultButtonBackground : btnData.BackgroundHex;
            string fg = string.IsNullOrWhiteSpace(btnData.ForegroundHex) ? _theme.DefaultButtonForeground : btnData.ForegroundHex;
            bool hasRight = BuildFunction(btnData, true).Commands.Length > 0;

            var btn = MakeBankButton(string.IsNullOrEmpty(btnData.Label) ? " " : btnData.Label, bg, fg, BuildTooltip(btnData), hasRight);
            btn.Click += async (_, _) =>
            {
                var (commands, flags, split) = BuildFunction(btnData, right: false);
                if (commands.Length > 0) await _engine.ExecuteAsync(commands, flags, split);
            };
            btn.MouseRightButtonUp += async (_, e) =>
            {
                e.Handled = true;
                var (commands, flags, split) = BuildFunction(btnData, right: true);
                if (commands.Length > 0) await _engine.ExecuteAsync(commands, flags, split);
            };
            ButtonBankGrid.Children.Add(btn);
        }
    }

    private static string BuildTooltip(DopusButton b)
    {
        if (!string.IsNullOrEmpty(b.Tooltip)) return b.Tooltip;
        var sb = new StringBuilder();
        var left = BuildFunction(b, false);
        var right = BuildFunction(b, true);
        if (left.Commands.Length > 0) sb.AppendLine($"LMB: {left.Commands.Replace("\n", " | ")}");
        if (right.Commands.Length > 0) sb.Append($"RMB: {right.Commands.Replace("\n", " | ")}");
        return sb.ToString().Trim();
    }

    private void EditButtons_Click(object sender, RoutedEventArgs e)
    {
        while (_buttons.Count < ButtonSlotCount) _buttons.Add(new DopusButton());
        var editor = new ButtonEditorWindow(_buttons.Take(ButtonSlotCount).ToList()) { Owner = this };
        if (editor.ShowDialog() != true) return;
        _buttons = editor.ResultButtons;
        if (editor.WasReset && (Settings.ButtonRows != DefaultButtons.Rows || Settings.ButtonColumns != DefaultButtons.Columns) &&
            MessageBox.Show(this, $"The default buttons are arranged for a {DefaultButtons.Columns} × {DefaultButtons.Rows} bank, like DOpus 4.\n\nSwitch the bank to that size?",
                            "WinOpus", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            Settings.ButtonRows = DefaultButtons.Rows;
            Settings.ButtonColumns = DefaultButtons.Columns;
            SaveLayout();
            ApplyButtonGridSize();
            _drivePage = 0;
            RenderDriveColumn();
        }
        while (_buttons.Count < ButtonSlotCount) _buttons.Add(new DopusButton());
        SaveButtons();
        RenderButtonBank();
    }

    private async void ReloadButtons_Click(object sender, RoutedEventArgs e)
    {
        LoadTheme();
        LoadLayout();
        ApplyTheme();
        LoadOrCreateButtons();
        RenderButtonBank();
        await RefreshDrivesAsync();
    }

    public void OpenButtonEditor() => EditButtons_Click(this, new RoutedEventArgs());
    public void OpenDriveEditor() => EditDrives_Click(this, new RoutedEventArgs());
    public void OpenThemeEditor() => Theme_Click(this, new RoutedEventArgs());
    public void ReloadConfiguration() => ReloadButtons_Click(this, new RoutedEventArgs());

    public void OpenConfigure()
    {
        var hub = new ConfigureHubWindow { Owner = this };
        hub.ShowDialog();
    }

    // ===================== Menus =====================

    private void MenuConfigure_Click(object sender, RoutedEventArgs e) => OpenConfigure();

    private void MenuAbout_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(this,
            "WinOpus\n\nA dual-pane file manager for Windows.\nInspired by classic Amiga dual-pane directory tools.\n\nNot affiliated with GPSoftware or Directory Opus.",
            "About WinOpus", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuRescan_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("RESCAN");
    private void MenuSwap_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("SWAP");
    private void MenuOther_Click(object sender, RoutedEventArgs e) => ActivateOtherWindow();
    private void MenuGetSizes_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("GETSIZES");
    private void MenuSelectAll_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("ALL");
    private void MenuNone_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("NONE");
    private void MenuInvert_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("TOGGLE");
    private void MenuSelect_Click(object sender, RoutedEventArgs e) => _ = _engine.ExecuteAsync("SELECT");
}
