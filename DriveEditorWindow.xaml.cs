using System.Collections.ObjectModel;
using System.IO;
using System.Windows;

namespace Opus4Net;

public partial class DriveEditorWindow : Window
{
    public List<DriveButton> ResultManualDrives { get; private set; } = new();

    private readonly ObservableCollection<DriveButton> _rows = new();

    public DriveEditorWindow(List<DriveButton> existingManual)
    {
        InitializeComponent();
        foreach (var d in existingManual)
            _rows.Add(new DriveButton
            {
                Label = d.Label,
                Path = d.Path,
                BackgroundHex = string.IsNullOrWhiteSpace(d.BackgroundHex) ? "#66AAAA" : d.BackgroundHex,
                ForegroundHex = string.IsNullOrWhiteSpace(d.ForegroundHex) ? "#000000" : d.ForegroundHex,
                IsAutomatic = false,
                Tooltip = d.Tooltip
            });
        DriveGrid.ItemsSource = _rows;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        _rows.Add(new DriveButton
        {
            Label = "New",
            Path = @"C:\",
            BackgroundHex = "#66AAAA",
            ForegroundHex = "#000000",
            IsAutomatic = false
        });
        DriveGrid.SelectedIndex = _rows.Count - 1;
        DriveGrid.ScrollIntoView(DriveGrid.SelectedItem);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (DriveGrid.SelectedItem is DriveButton d)
            _rows.Remove(d);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        string current = (DriveGrid.SelectedItem as DriveButton)?.Path ?? @"C:\";
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Folder to map" };
        if (Directory.Exists(current)) picker.InitialDirectory = current;
        if (picker.ShowDialog(this) != true) return;
        string path = picker.FolderName;

        path = path.Trim().Trim('"');
        if (DriveGrid.SelectedItem is DriveButton d)
        {
            d.Path = path;
            if (string.IsNullOrWhiteSpace(d.Label) || d.Label == "New")
            {
                string name = Path.GetFileName(path.TrimEnd('\\', '/'));
                d.Label = string.IsNullOrEmpty(name) ? path : name;
            }
            DriveGrid.Items.Refresh();
        }
        else
        {
            string name = Path.GetFileName(path.TrimEnd('\\', '/'));
            _rows.Add(new DriveButton
            {
                Label = string.IsNullOrEmpty(name) ? path : name,
                Path = path,
                BackgroundHex = "#66AAAA",
                ForegroundHex = "#000000",
                IsAutomatic = false
            });
            DriveGrid.SelectedIndex = _rows.Count - 1;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultManualDrives = _rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Path))
            .Select(r =>
            {
                r.IsAutomatic = false;
                if (string.IsNullOrWhiteSpace(r.Label))
                    r.Label = r.Path;
                if (string.IsNullOrWhiteSpace(r.Tooltip))
                    r.Tooltip = $"{r.Label} → {r.Path}\nLMB: go here  •  RMB: next drive page";
                return r;
            })
            .ToList();
        DialogResult = true;
        Close();
    }

    private void BgColor_Click(object sender, RoutedEventArgs e)
    {
        if (DriveGrid.SelectedItem is not DriveButton d) return;
        string? hex = ColorPickerDialog.Pick(this, d.BackgroundHex);
        if (hex != null) { d.BackgroundHex = hex; DriveGrid.Items.Refresh(); }
    }

    private void FgColor_Click(object sender, RoutedEventArgs e)
    {
        if (DriveGrid.SelectedItem is not DriveButton d) return;
        string? hex = ColorPickerDialog.Pick(this, d.ForegroundHex);
        if (hex != null) { d.ForegroundHex = hex; DriveGrid.Items.Refresh(); }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
