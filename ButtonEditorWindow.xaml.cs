using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Opus4Net;

public partial class ButtonEditorWindow : Window
{
    public List<DopusButton> ResultButtons { get; private set; } = new();

    private readonly ObservableCollection<ButtonEditModel> _models = new();
    private ButtonEditModel? _current;
    private bool _loading;
    private bool _ready;

    public ButtonEditorWindow(List<DopusButton> current, int focusIndex = -1)
    {
        InitializeComponent();

        try
        {
            var source = current ?? new List<DopusButton>();
            for (int i = 0; i < source.Count; i++)
                _models.Add(ButtonEditModel.FromDopusButton(i, source[i] ?? new DopusButton()));

            while (_models.Count < 24)
                _models.Add(ButtonEditModel.FromDopusButton(_models.Count, new DopusButton { Label = "", BackgroundHex = "#999999" }));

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
                BgBox.Text = string.IsNullOrWhiteSpace(_current.BackgroundHex) ? "#AAAAAA" : _current.BackgroundHex;
                FgBox.Text = string.IsNullOrWhiteSpace(_current.ForegroundHex) ? "#000000" : _current.ForegroundHex;
                TooltipBox.Text = _current.Tooltip ?? "";

                LeftType.SelectedIndex = _current.LeftIsExternal ? 1 : 0;
                LeftCmdBox.Text = _current.LeftCommand ?? "";
                LeftArgsBox.Text = _current.LeftArgs ?? "";
                LeftSequenceCheck.IsChecked = _current.LeftIsSequence;

                if (string.IsNullOrWhiteSpace(_current.RightCommand) && string.IsNullOrWhiteSpace(_current.RightArgs))
                    RightType.SelectedIndex = 2;
                else
                    RightType.SelectedIndex = _current.RightIsExternal ? 1 : 0;

                RightCmdBox.Text = _current.RightCommand ?? "";
                RightArgsBox.Text = _current.RightArgs ?? "";
                RightSequenceCheck.IsChecked = _current.RightIsSequence;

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
        if (LeftArgsLabel != null)
            LeftArgsLabel.Text = LeftSequenceCheck?.IsChecked == true ? "Sequence:" : "Arguments:";

        bool rightNone = RightType.SelectedIndex == 2;
        bool rightExt = RightType.SelectedIndex == 1;
        if (RightCmdBox != null) RightCmdBox.IsEnabled = !rightNone;
        if (RightArgsBox != null) RightArgsBox.IsEnabled = !rightNone;
        if (RightSequenceCheck != null) RightSequenceCheck.IsEnabled = !rightNone;
        if (RightCmdLabel != null) RightCmdLabel.Text = rightExt ? "Program:" : "Command:";
    }

    private void CommitCurrentToModel(bool refreshList = true)
    {
        if (_current == null || _loading || !_ready) return;
        if (LabelBox == null) return;

        _current.Label = LabelBox.Text?.Trim() ?? "";
        _current.BackgroundHex = string.IsNullOrWhiteSpace(BgBox.Text) ? "#AAAAAA" : BgBox.Text.Trim();
        _current.ForegroundHex = string.IsNullOrWhiteSpace(FgBox.Text) ? "#000000" : FgBox.Text.Trim();
        _current.Tooltip = TooltipBox.Text?.Trim() ?? "";

        _current.LeftIsExternal = LeftType.SelectedIndex == 1;
        _current.LeftCommand = LeftCmdBox.Text?.Trim() ?? "";
        _current.LeftArgs = LeftArgsBox.Text ?? "";
        _current.LeftIsSequence = LeftSequenceCheck.IsChecked == true;

        if (RightType.SelectedIndex == 2)
        {
            _current.RightIsExternal = false;
            _current.RightCommand = "";
            _current.RightArgs = "";
            _current.RightIsSequence = false;
        }
        else
        {
            _current.RightIsExternal = RightType.SelectedIndex == 1;
            _current.RightCommand = RightCmdBox.Text?.Trim() ?? "";
            _current.RightArgs = RightArgsBox.Text ?? "";
            _current.RightIsSequence = RightSequenceCheck.IsChecked == true;
        }

        // Refresh display label without re-entering SelectionChanged via SelectedIndex bounce
        if (refreshList)
            ButtonList.Items.Refresh();
    }

    private void BgColour_Click(object sender, RoutedEventArgs e)
    {
        string? hex = ColorPickerDialog.Pick(this, BgBox.Text);
        if (hex != null) BgBox.Text = hex;
    }

    private void FgColour_Click(object sender, RoutedEventArgs e)
    {
        string? hex = ColorPickerDialog.Pick(this, FgBox.Text);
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

        if (token is "{Rs}" or "{Rp}" or "{Rf}")
        {
            string prompt = token switch
            {
                "{Rs}" => "Enter text",
                "{Rp}" => "Enter path",
                "{Rf}" => "Enter filename",
                _ => "Value"
            };
            token = $"{token[..3]}\"{prompt}\"}}";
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
    {
        if (RightArgsBox.IsKeyboardFocusWithin)
            InsertToken(RightArgsBox);
        else
            InsertToken(LeftArgsBox);
    }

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

        var defaults = CreateDefaults();
        _models.Clear();
        for (int i = 0; i < defaults.Count; i++)
            _models.Add(ButtonEditModel.FromDopusButton(i, defaults[i]));
        if (_models.Count > 0) ButtonList.SelectedIndex = 0;
    }

    private static List<DopusButton> CreateDefaults()
    {
        var list = new List<DopusButton>
        {
            new() { Label = "All", LeftCommand = "SELECTALL", RightCommand = "NONE", BackgroundHex = "#99AA99", Tooltip = "LMB Select All / RMB Deselect" },
            new() { Label = "None", LeftCommand = "NONE", RightCommand = "SELECTALL", BackgroundHex = "#99AA99" },
            new() { Label = "Invert", LeftCommand = "INVERT", BackgroundHex = "#99AA99" },
            new() { Label = "Copy", LeftCommand = "COPY", RightCommand = "MOVE", BackgroundHex = "#88AACC", Tooltip = "LMB Copy / RMB Move" },
            new() { Label = "Move", LeftCommand = "MOVE", RightCommand = "COPY", BackgroundHex = "#88AACC" },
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
    public string BackgroundHex { get; set; } = "#AAAAAA";
    public string ForegroundHex { get; set; } = "#000000";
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
        BackgroundHex = string.IsNullOrWhiteSpace(b.BackgroundHex) ? "#AAAAAA" : b.BackgroundHex,
        ForegroundHex = string.IsNullOrWhiteSpace(b.ForegroundHex) ? "#000000" : b.ForegroundHex,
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
        BackgroundHex = BackgroundHex,
        ForegroundHex = ForegroundHex,
        Tooltip = Tooltip
    };
}
