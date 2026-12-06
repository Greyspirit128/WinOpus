using System.Windows;
using System.Windows.Controls;

namespace Opus4Net;

public partial class LayoutDialog : Window
{
    public int ResultRows { get; private set; }
    public int ResultColumns { get; private set; }

    public LayoutDialog(int rows, int cols)
    {
        InitializeComponent();
        for (int i = 1; i <= 12; i++)
        {
            RowsBox.Items.Add(i.ToString());
            ColsBox.Items.Add(i.ToString());
        }
        RowsBox.SelectedItem = Math.Clamp(rows, 1, 12).ToString();
        ColsBox.SelectedItem = Math.Clamp(cols, 1, 12).ToString();
        RowsBox.SelectionChanged += (_, _) => UpdateTotal();
        ColsBox.SelectionChanged += (_, _) => UpdateTotal();
        UpdateTotal();
    }

    private void UpdateTotal()
    {
        int r = int.TryParse(RowsBox.SelectedItem as string, out var rr) ? rr : 1;
        int c = int.TryParse(ColsBox.SelectedItem as string, out var cc) ? cc : 1;
        TotalLabel.Text = $"Total function buttons: {r * c}";
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ResultRows = int.Parse((string)RowsBox.SelectedItem!);
        ResultColumns = int.Parse((string)ColsBox.SelectedItem!);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
