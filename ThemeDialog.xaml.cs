using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Opus4Net;

public partial class ThemeDialog : Window
{
    public UiTheme ResultTheme { get; private set; }

    private readonly Dictionary<string, TextBox> _boxes = new();
    private readonly Dictionary<string, Border> _swatches = new();

    private static readonly (string Key, string Label, Func<UiTheme, string> Get, Action<UiTheme, string> Set)[] Fields =
    {
        ("WindowBackground",      "Window background",       t => t.WindowBackground,      (t, v) => t.WindowBackground = v),
        ("ListerBackground",      "Lister background",       t => t.ListerBackground,      (t, v) => t.ListerBackground = v),
        ("SourceHeader",          "Source header",           t => t.SourceHeader,          (t, v) => t.SourceHeader = v),
        ("DestHeader",            "Destination header",      t => t.DestHeader,            (t, v) => t.DestHeader = v),
        ("ButtonBankBackground",  "Button bank background",  t => t.ButtonBankBackground,  (t, v) => t.ButtonBankBackground = v),
        ("TopBarBackground",      "Top bar background",      t => t.TopBarBackground,      (t, v) => t.TopBarBackground = v),
        ("TopBarForeground",      "Top bar text",            t => t.TopBarForeground,      (t, v) => t.TopBarForeground = v),
        ("PathBarBackground",     "Path bar background",     t => t.PathBarBackground,     (t, v) => t.PathBarBackground = v),
        ("DriveStripBackground",  "Drive column background",  t => t.DriveStripBackground,  (t, v) => t.DriveStripBackground = v),
        ("DefaultButtonBackground","Default button bg",      t => t.DefaultButtonBackground,(t,v) => t.DefaultButtonBackground = v),
        ("DefaultButtonForeground","Default button text",    t => t.DefaultButtonForeground,(t,v) => t.DefaultButtonForeground = v),
        ("SelectedItemBackground","Selected item bg",        t => t.SelectedItemBackground,(t, v) => t.SelectedItemBackground = v),
        ("SelectedItemForeground","Selected item text",      t => t.SelectedItemForeground,(t, v) => t.SelectedItemForeground = v),
        ("DirectoryForeground",   "Directory name colour",   t => t.DirectoryForeground,   (t, v) => t.DirectoryForeground = v),
        ("FileForeground",        "File name colour",        t => t.FileForeground,        (t, v) => t.FileForeground = v),
        ("DriveButtonBackground", "Drive button background", t => t.DriveButtonBackground, (t, v) => t.DriveButtonBackground = v),
        ("DriveButtonForeground", "Drive button text",       t => t.DriveButtonForeground, (t, v) => t.DriveButtonForeground = v),
        ("BevelLight",            "Button bevel, light edge", t => t.BevelLight,           (t, v) => t.BevelLight = v),
        ("BevelDark",             "Button bevel, dark edge",  t => t.BevelDark,            (t, v) => t.BevelDark = v),
    };

    public ThemeDialog(UiTheme current)
    {
        InitializeComponent();
        ResultTheme = Clone(current);
        BuildFields();
        BuildFontPickers();
    }

    private void BuildFontPickers()
    {
        var families = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var box in new[] { ButtonFontBox, ListerFontBox })
            foreach (var f in families) box.Items.Add(f);
        foreach (var box in new[] { ButtonSizeBox, ListerSizeBox })
            foreach (var size in new[] { 8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 20 }) box.Items.Add(size.ToString());
        ShowFonts(ResultTheme);
    }

    private void ShowFonts(UiTheme t)
    {
        ButtonFontBox.Text = t.ButtonFont;
        ButtonSizeBox.Text = t.ButtonFontSize.ToString("0.#");
        ListerFontBox.Text = t.ListerFont;
        ListerSizeBox.Text = t.ListerFontSize.ToString("0.#");
    }

    private void CommitFonts()
    {
        if (!string.IsNullOrWhiteSpace(ButtonFontBox.Text)) ResultTheme.ButtonFont = ButtonFontBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(ListerFontBox.Text)) ResultTheme.ListerFont = ListerFontBox.Text.Trim();
        if (double.TryParse(ButtonSizeBox.Text, out double bs)) ResultTheme.ButtonFontSize = Math.Clamp(bs, 6, 40);
        if (double.TryParse(ListerSizeBox.Text, out double ls)) ResultTheme.ListerFontSize = Math.Clamp(ls, 6, 40);
    }

    private void BuildFields()
    {
        ColourGrid.RowDefinitions.Clear();
        ColourGrid.Children.Clear();
        _boxes.Clear();
        _swatches.Clear();

        for (int i = 0; i < Fields.Length; i++)
        {
            ColourGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var (key, label, get, _) = Fields[i];
            string value = get(ResultTheme);

            var lbl = new TextBlock
            {
                Text = label + ":",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 8, 3)
            };
            Grid.SetRow(lbl, i);
            Grid.SetColumn(lbl, 0);
            ColourGrid.Children.Add(lbl);

            var box = new TextBox
            {
                Text = value,
                Style = (Style)FindResource("PathBox"),
                Margin = new Thickness(0, 2, 4, 2)
            };
            box.TextChanged += (_, _) => UpdateSwatch(key, box.Text);
            Grid.SetRow(box, i);
            Grid.SetColumn(box, 1);
            ColourGrid.Children.Add(box);
            _boxes[key] = box;

            var swatch = new Border
            {
                Width = 28,
                Height = 20,
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 2, 0, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(swatch, i);
            Grid.SetColumn(swatch, 2);
            ColourGrid.Children.Add(swatch);
            _swatches[key] = swatch;
            UpdateSwatch(key, value);
        }
    }

    private void UpdateSwatch(string key, string hex)
    {
        if (!_swatches.TryGetValue(key, out var swatch)) return;
        try
        {
            swatch.Background = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        }
        catch
        {
            swatch.Background = Brushes.Transparent;
        }
    }

    private void CommitBoxesToTheme()
    {
        for (int i = 0; i < Fields.Length; i++)
        {
            var (key, _, _, set) = Fields[i];
            if (_boxes.TryGetValue(key, out var box))
            {
                string v = box.Text.Trim();
                if (!string.IsNullOrEmpty(v))
                    set(ResultTheme, v);
            }
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        CommitBoxesToTheme();
        CommitFonts();
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void PresetClassic_Click(object sender, RoutedEventArgs e) => ApplyPreset(Classic());
    private void PresetDark_Click(object sender, RoutedEventArgs e) => ApplyPreset(Dark());
    private void PresetAmiga_Click(object sender, RoutedEventArgs e) => ApplyPreset(Amiga());

    private void ApplyPreset(UiTheme t)
    {
        ResultTheme = t;
        ShowFonts(t);
        foreach (var (key, _, get, _) in Fields)
        {
            if (_boxes.TryGetValue(key, out var box))
            {
                box.Text = get(t);
                UpdateSwatch(key, box.Text);
            }
        }
    }

    public static UiTheme Classic() => new();

    public static UiTheme Dark() => new()
    {
        WindowBackground = "#2D2D2D",
        ListerBackground = "#3C3C3C",
        SourceHeader = "#E67E22",
        DestHeader = "#34495E",
        ButtonBankBackground = "#333333",
        TopBarBackground = "#1A5276",
        TopBarForeground = "#EEEEEE",
        PathBarBackground = "#444444",
        DriveStripBackground = "#333333",
        DefaultButtonBackground = "#555555",
        DefaultButtonForeground = "#EEEEEE",
        SelectedItemBackground = "#1A5276",
        SelectedItemForeground = "#FFFFFF",
        DirectoryForeground = "#5DADE2",
        FileForeground = "#DDDDDD",
        DriveButtonBackground = "#1A6B6B",
        DriveButtonForeground = "#EEEEEE"
    };

    /// <summary>Directory Opus 4 on an Amiga: grey screen, blue/orange/purple/red palette.</summary>
    public static UiTheme Amiga() => new()
    {
        WindowBackground = "#ADAAAD",
        ListerBackground = "#ADAAAD",
        SourceHeader = "#CA2200",
        DestHeader = "#6B6B6B",
        ButtonBankBackground = "#ADAAAD",
        TopBarBackground = "#ADAAAD",
        TopBarForeground = "#000000",
        PathBarBackground = "#ADAAAD",
        DriveStripBackground = "#ADAAAD",
        DefaultButtonBackground = "#ADAAAD",
        DefaultButtonForeground = "#000000",
        SelectedItemBackground = "#0055BD",
        SelectedItemForeground = "#FFFFFF",
        DirectoryForeground = "#0055BD",
        FileForeground = "#000000",
        DriveButtonBackground = "#ADAAAD",
        DriveButtonForeground = "#000000",
        BevelLight = "#FFFFFF",
        BevelDark = "#000000",
        ButtonFont = "Consolas",
        ButtonFontSize = 13,
        ListerFont = "Consolas",
        ListerFontSize = 12
    };

    private static UiTheme Clone(UiTheme t)
        => System.Text.Json.JsonSerializer.Deserialize<UiTheme>(System.Text.Json.JsonSerializer.Serialize(t)) ?? new UiTheme();
}
