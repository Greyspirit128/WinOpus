using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Opus4Net;

public partial class ButtonEditorWindow : Window
{
    public List<DopusButton> ResultButtons { get; private set; } = new();
    /// <summary>True if the user pressed Reset to Defaults (the defaults are laid out for 7 × 6).</summary>
    public bool WasReset { get; private set; }

    private readonly ObservableCollection<ButtonEditModel> _models = new();
    private ButtonEditModel? _current;
    private bool _loading;
    private bool _ready;
    private TextBox? _lastArgsBox; // where a double-clicked token goes

    public ButtonEditorWindow(List<DopusButton> current, int focusIndex = -1)
    {
        InitializeComponent();

        try
        {
            LeftArgsBox.GotKeyboardFocus += (_, _) => _lastArgsBox = LeftArgsBox;
            RightArgsBox.GotKeyboardFocus += (_, _) => _lastArgsBox = RightArgsBox;
            BuildFlagPanel(LeftFlagsPanel);
            BuildFlagPanel(RightFlagsPanel);

            var source = current ?? new List<DopusButton>();
            for (int i = 0; i < source.Count; i++)
                _models.Add(ButtonEditModel.FromDopusButton(i, source[i] ?? new DopusButton()));
            if (_models.Count == 0)
                foreach (var b in DefaultButtons.Create())
                    _models.Add(ButtonEditModel.FromDopusButton(_models.Count, b));

            ButtonList.ItemsSource = _models;
            _ready = true;

            // Defer selection so fields exist and we avoid ctor-time SelectionChanged side effects
            int idx = focusIndex >= 0 && focusIndex < _models.Count ? focusIndex : 0;
            Loaded += (_, _) =>
            {
                try
                {
                    if (_models.Count > 0)
                        ButtonList.SelectedIndex = idx;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not select button:\n" + ex.Message, "WinOpus");
                }
            };
        }
        catch (Exception ex)
        {
            MessageBox.Show("Button editor failed to open:\n" + ex.Message, "WinOpus");
        }
    }

    private void ButtonList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        try
        {
            CommitCurrentToModel(refreshList: false);
            _current = ButtonList.SelectedItem as ButtonEditModel;
            EditorPanel.IsEnabled = _current != null;
            if (_current == null) return;

            _loading = true;
            try
            {
                LabelBox.Text = _current.Label ?? "";
                BgBox.Text = _current.BackgroundHex ?? "";
                FgBox.Text = _current.ForegroundHex ?? "";
                TooltipBox.Text = _current.Tooltip ?? "";

                LeftType.SelectedIndex = _current.LeftIsExternal ? 1 : 0;
                LeftCmdBox.Text = _current.LeftCommand ?? "";
                LeftArgsBox.Text = _current.LeftArgs ?? "";
                LeftSequenceCheck.IsChecked = _current.LeftIsSequence;
                SetFlags(LeftFlagsPanel, _current.LeftFlags);

                if (string.IsNullOrWhiteSpace(_current.RightCommand) && string.IsNullOrWhiteSpace(_current.RightArgs))
                    RightType.SelectedIndex = 2;
                else
                    RightType.SelectedIndex = _current.RightIsExternal ? 1 : 0;

                RightCmdBox.Text = _current.RightCommand ?? "";
                RightArgsBox.Text = _current.RightArgs ?? "";
                RightSequenceCheck.IsChecked = _current.RightIsSequence;
                SetFlags(RightFlagsPanel, _current.RightFlags);

                UpdateFieldLabels();
            }
            finally { _loading = false; }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Error loading button:\n" + ex.Message, "WinOpus");
        }
    }

    private void FunctionType_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !_ready) return;
        UpdateFieldLabels();
    }

    private void UpdateFieldLabels()
    {
        if (LeftType == null || RightType == null) return;

        bool leftExt = LeftType.SelectedIndex == 1;
        if (LeftCmdLabel != null) LeftCmdLabel.Text = leftExt ? "Program:" : "Command:";
        if (LeftArgsLabel != null) LeftArgsLabel.Text = "Arguments:";

        bool rightNone = RightType.SelectedIndex == 2;
        bool rightExt = RightType.SelectedIndex == 1;
        if (RightCmdBox != null) RightCmdBox.IsEnabled = !rightNone;
        if (RightArgsBox != null) RightArgsBox.IsEnabled = !rightNone;
        if (RightSequenceCheck != null) RightSequenceCheck.IsEnabled = !rightNone;
        if (RightFlagsPanel != null) RightFlagsPanel.IsEnabled = !rightNone;
        if (RightCmdLabel != null) RightCmdLabel.Text = rightExt ? "Program:" : "Command:";
    }

    private void CommitCurrentToModel(bool refreshList = true)
    {
        if (_current == null || _loading || !_ready) return;
        if (LabelBox == null) return;

        _current.Label = LabelBox.Text?.Trim() ?? "";
        // Blank colour = use the theme's default button colours.
        _current.BackgroundHex = BgBox.Text?.Trim() ?? "";
        _current.ForegroundHex = FgBox.Text?.Trim() ?? "";
        _current.Tooltip = TooltipBox.Text?.Trim() ?? "";

        _current.LeftIsExternal = LeftType.SelectedIndex == 1;
        _current.LeftCommand = LeftCmdBox.Text?.Trim() ?? "";
        _current.LeftArgs = LeftArgsBox.Text ?? "";
        _current.LeftIsSequence = LeftSequenceCheck.IsChecked == true;
        _current.LeftFlags = GetFlags(LeftFlagsPanel);

        if (RightType.SelectedIndex == 2)
        {
            _current.RightIsExternal = false;
            _current.RightCommand = "";
            _current.RightArgs = "";
            _current.RightIsSequence = false;
            _current.RightFlags = FunctionFlags.None;
        }
        else
        {
            _current.RightIsExternal = RightType.SelectedIndex == 1;
            _current.RightCommand = RightCmdBox.Text?.Trim() ?? "";
            _current.RightArgs = RightArgsBox.Text ?? "";
            _current.RightIsSequence = RightSequenceCheck.IsChecked == true;
            _current.RightFlags = GetFlags(RightFlagsPanel);
        }

        // Refresh display label without re-entering SelectionChanged via SelectedIndex bounce
        if (refreshList)
            ButtonList.Items.Refresh();
    }

    private void BgColour_Click(object sender, RoutedEventArgs e)
    {
        string? hex = ColorPickerDialog.Pick(this, string.IsNullOrWhiteSpace(BgBox.Text) ? "#AAAAAA" : BgBox.Text);
        if (hex != null) BgBox.Text = hex;
    }

    private void FgColour_Click(object sender, RoutedEventArgs e)
    {
        string? hex = ColorPickerDialog.Pick(this, string.IsNullOrWhiteSpace(FgBox.Text) ? "#000000" : FgBox.Text);
        if (hex != null) FgBox.Text = hex;
    }

    private void BrowseLeftExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Select program", Filter = "Programs (*.exe)|*.exe|All files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            LeftType.SelectedIndex = 1;
            LeftCmdBox.Text = dlg.FileName;
        }
    }

    private void BrowseRightExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Select program", Filter = "Programs (*.exe)|*.exe|All files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
        {
            RightType.SelectedIndex = 1;
            RightCmdBox.Text = dlg.FileName;
        }
    }

    private string? GetSelectedToken()
    {
        if (TokenList.SelectedItem is ListBoxItem item && item.Tag is string tag)
            return tag;
        return null;
    }

    private void InsertToken(TextBox target)
    {
        string? token = GetSelectedToken();
        if (token == null) return;

        if (token is "{Rs}" or "{Rd}" or "{Rf}" or "{RF}")
        {
            string prompt = token switch
            {
                "{Rs}" => "Enter text:",
                "{Rd}" => "Select a directory:",
                "{Rf}" => "Select a file:",
                _ => "Select files:"
            };
            // DOpus 4 form: {RsTitle: Default}
            token = $"{token[..3]}{prompt}}}";
        }
        else if (token == "{env:}")
        {
            token = "{env:PATH}";
        }

        int caret = target.CaretIndex;
        if (caret < 0) caret = target.Text?.Length ?? 0;
        target.Text = (target.Text ?? "").Insert(caret, token);
        target.CaretIndex = caret + token.Length;
        target.Focus();
    }

    private void InsertLeft_Click(object sender, RoutedEventArgs e) => InsertToken(LeftArgsBox);
    private void InsertRight_Click(object sender, RoutedEventArgs e) => InsertToken(RightArgsBox);

    private void TokenList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => InsertToken(_lastArgsBox ?? LeftArgsBox);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CommitCurrentToModel(refreshList: false);
            ResultButtons = _models.Select(m => m.ToDopusButton()).ToList();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not save buttons:\n" + ex.Message, "WinOpus");
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Reset all buttons to defaults?", "Reset",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        WasReset = true;
        var defaults = DefaultButtons.Create();
        while (defaults.Count < _models.Count) defaults.Add(new DopusButton());
        _models.Clear();
        for (int i = 0; i < defaults.Count; i++)
            _models.Add(ButtonEditModel.FromDopusButton(i, defaults[i]));
        if (_models.Count > 0) ButtonList.SelectedIndex = 0;
    }

    // ---------- function flags ----------

    private static readonly (FunctionFlags Flag, string Label, string Tip)[] FlagInfo =
    {
        (FunctionFlags.DoAllFiles, "Do all files", "Run once per selected entry ({f} / {o} take each in turn)"),
        (FunctionFlags.RunAsync, "Run async", "Don't wait for the program to finish"),
        (FunctionFlags.OutputWindow, "Output window", "Run in a console window that waits for a key"),
        (FunctionFlags.OutputToFile, "Output to viewer", "Capture the output and show it in the text viewer"),
        (FunctionFlags.CdDestination, "CD destination", "Working directory = destination (default is source)"),
        (FunctionFlags.RescanSource, "Rescan source", "Re-read the source window afterwards"),
        (FunctionFlags.RescanDestination, "Rescan dest", "Re-read the destination window afterwards"),
        (FunctionFlags.NoFilenameQuote, "No filename quote", "Don't put quotes round names from {f} {F} {o} {O}"),
        (FunctionFlags.RecursiveDirs, "Recursive dirs", "Selected directories expand to all files inside them"),
    };

    private static void BuildFlagPanel(WrapPanel panel)
    {
        panel.Children.Clear();
        foreach (var (flag, label, tip) in FlagInfo)
            panel.Children.Add(new CheckBox { Content = label, Tag = flag, ToolTip = tip, Margin = new Thickness(0, 2, 12, 2) });
    }

    private static void SetFlags(WrapPanel panel, FunctionFlags flags)
    {
        foreach (CheckBox cb in panel.Children.OfType<CheckBox>())
            cb.IsChecked = flags.HasFlag((FunctionFlags)cb.Tag);
    }

    private static FunctionFlags GetFlags(WrapPanel panel)
    {
        var f = FunctionFlags.None;
        foreach (CheckBox cb in panel.Children.OfType<CheckBox>())
            if (cb.IsChecked == true) f |= (FunctionFlags)cb.Tag;
        return f;
    }
}

internal class ButtonEditModel
{
    public int Index { get; set; }
    public string Label { get; set; } = "";
    public string LeftCommand { get; set; } = "";
    public string RightCommand { get; set; } = "";
    public string LeftArgs { get; set; } = "";
    public string RightArgs { get; set; } = "";
    public bool LeftIsExternal { get; set; }
    public bool RightIsExternal { get; set; }
    public bool LeftIsSequence { get; set; }
    public bool RightIsSequence { get; set; }
    public FunctionFlags LeftFlags { get; set; }
    public FunctionFlags RightFlags { get; set; }
    public string BackgroundHex { get; set; } = "";
    public string ForegroundHex { get; set; } = "";
    public string Tooltip { get; set; } = "";

    public string DisplayLabel
    {
        get
        {
            string name = string.IsNullOrWhiteSpace(Label) ? "(empty)" : Label;
            string r = string.IsNullOrWhiteSpace(RightCommand) && string.IsNullOrWhiteSpace(RightArgs) ? "" : "  [R]";
            return $"{Index + 1,2}. {name}{r}";
        }
    }

    public static ButtonEditModel FromDopusButton(int index, DopusButton b) => new()
    {
        Index = index,
        Label = b.Label ?? "",
        LeftCommand = b.LeftCommand ?? "",
        RightCommand = b.RightCommand ?? "",
        LeftArgs = b.LeftArgs ?? "",
        RightArgs = b.RightArgs ?? "",
        LeftIsExternal = b.LeftIsExternal,
        RightIsExternal = b.RightIsExternal,
        LeftIsSequence = b.LeftIsSequence,
        RightIsSequence = b.RightIsSequence,
        LeftFlags = b.LeftFlags,
        RightFlags = b.RightFlags,
        BackgroundHex = b.BackgroundHex ?? "",
        ForegroundHex = b.ForegroundHex ?? "",
        Tooltip = b.Tooltip ?? ""
    };

    public DopusButton ToDopusButton() => new()
    {
        Label = Label,
        LeftCommand = LeftCommand,
        RightCommand = RightCommand,
        LeftArgs = LeftArgs,
        RightArgs = RightArgs,
        LeftIsExternal = LeftIsExternal,
        RightIsExternal = RightIsExternal,
        LeftIsSequence = LeftIsSequence,
        RightIsSequence = RightIsSequence,
        LeftFlags = LeftFlags,
        RightFlags = RightFlags,
        BackgroundHex = BackgroundHex,
        ForegroundHex = ForegroundHex,
        Tooltip = Tooltip
    };
}
