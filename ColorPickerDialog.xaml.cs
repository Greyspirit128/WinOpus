using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Opus4Net;

public partial class ColorPickerDialog : Window
{
    public string ResultHex { get; private set; } = "#AAAAAA";
    private bool _syncing;

    private static readonly string[] Presets =
    {
        "#000000","#333333","#666666","#888888","#999999","#AAAAAA","#CCCCCC","#FFFFFF",
        "#0055AA","#003399","#1A5276","#66AAAA","#88AACC","#99BB99","#99AA99","#BBBB88",
        "#CCAA88","#CC7777","#FF8800","#B9770E","#AA5555","#AA66AA","#55AAAA","#55AA55",
        "#FFFF88","#FFAA55","#FF5555","#FF55FF","#55FFFF","#55FF55","#AAAAFF","#FFAAAA",
        "#2D2D2D","#3C3C3C","#555555","#1A6B6B","#5DADE2","#EEEEEE","#BBAA88","#777777",
    };

    public ColorPickerDialog(string initialHex = "#AAAAAA")
    {
        InitializeComponent();
        ResultHex = initialHex;
        BuildPalette();
        SetFromHex(initialHex);
    }

    private void BuildPalette()
    {
        foreach (var hex in Presets)
        {
            var rect = new Rectangle
            {
                Fill = BrushFrom(hex),
                Stroke = Brushes.Black,
                StrokeThickness = 1,
                Margin = new Thickness(2),
                Tag = hex,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            rect.MouseLeftButtonDown += (_, _) => SetFromHex((string)rect.Tag);
            Palette.Children.Add(rect);
        }
    }

    private void SetFromHex(string hex)
    {
        _syncing = true;
        try
        {
            var c = ((SolidColorBrush)BrushFrom(hex)).Color;
            R.Value = c.R; G.Value = c.G; B.Value = c.B;
            RBox.Text = c.R.ToString();
            GBox.Text = c.G.ToString();
            BBox.Text = c.B.ToString();
            HexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            ResultHex = HexBox.Text;
            Preview.Background = BrushFrom(ResultHex);
        }
        finally { _syncing = false; }
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            byte r = (byte)R.Value, g = (byte)G.Value, b = (byte)B.Value;
            RBox.Text = r.ToString(); GBox.Text = g.ToString(); BBox.Text = b.ToString();
            ResultHex = $"#{r:X2}{g:X2}{b:X2}";
            HexBox.Text = ResultHex;
            Preview.Background = BrushFrom(ResultHex);
        }
        finally { _syncing = false; }
    }

    private void Hex_Changed(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        if (byte.TryParse(RBox.Text, out byte r) && byte.TryParse(GBox.Text, out byte g) && byte.TryParse(BBox.Text, out byte b))
        {
            _syncing = true;
            try
            {
                R.Value = r; G.Value = g; B.Value = b;
                ResultHex = $"#{r:X2}{g:X2}{b:X2}";
                HexBox.Text = ResultHex;
                Preview.Background = BrushFrom(ResultHex);
            }
            finally { _syncing = false; }
        }
    }

    private void HexBox_Changed(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        string h = HexBox.Text.Trim();
        if (!h.StartsWith("#")) h = "#" + h;
        if (h.Length == 7)
        {
            try
            {
                SetFromHex(h);
            }
            catch { }
        }
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch { return Brushes.Gray; }
    }

    private void Ok_Click(object sender, RoutedEventArgs e) { DialogResult = true; Close(); }
    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }

    public static string? Pick(Window owner, string initial)
    {
        var dlg = new ColorPickerDialog(initial) { Owner = owner };
        return dlg.ShowDialog() == true ? dlg.ResultHex : null;
    }
}
