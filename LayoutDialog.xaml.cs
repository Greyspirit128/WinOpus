using System.Windows;
using Opus4Net.Core;

namespace Opus4Net;

/// <summary>Button bank size plus the Operations options (replace policy, delete behaviour).</summary>
public partial class LayoutDialog : Window
{
    public LayoutSettings Result { get; private set; }

    public LayoutDialog(LayoutSettings current)
    {
        InitializeComponent();
        Result = new LayoutSettings
        {
            ButtonRows = current.ButtonRows,
            ButtonColumns = current.ButtonColumns,
            ButtonHeight = current.ButtonHeight,
            ReplacePolicy = current.ReplacePolicy,
            DeleteToRecycleBin = current.DeleteToRecycleBin,
            ConfirmDelete = current.ConfirmDelete
        };

        for (int i = 1; i <= 12; i++)
        {
            RowsBox.Items.Add(i.ToString());
            ColsBox.Items.Add(i.ToString());
        }
        RowsBox.SelectedItem = Math.Clamp(current.ButtonRows, 1, 12).ToString();
        ColsBox.SelectedItem = Math.Clamp(current.ButtonColumns, 1, 12).ToString();
        foreach (int h in new[] { 14, 15, 16, 17, 18, 20, 22, 24, 28, 32 }) HeightBox.Items.Add(h.ToString());
        if (!HeightBox.Items.Contains(current.ButtonHeight.ToString())) HeightBox.Items.Add(current.ButtonHeight.ToString());
        HeightBox.SelectedItem = current.ButtonHeight.ToString();
        RowsBox.SelectionChanged += (_, _) => UpdateTotal();
        ColsBox.SelectionChanged += (_, _) => UpdateTotal();
        UpdateTotal();

        ReplaceAsk.IsChecked = current.ReplacePolicy == ReplacePolicy.Ask;
        ReplaceAlways.IsChecked = current.ReplacePolicy == ReplacePolicy.Always;
        ReplaceNever.IsChecked = current.ReplacePolicy == ReplacePolicy.Never;
        ReplaceOlder.IsChecked = current.ReplacePolicy == ReplacePolicy.OlderOnly;
        RecycleCheck.IsChecked = current.DeleteToRecycleBin;
        ConfirmCheck.IsChecked = current.ConfirmDelete;
    }

    private static int Parse(object? item) => int.TryParse(item as string, out int v) ? v : 1;

    private void UpdateTotal()
        => TotalLabel.Text = $"Total function buttons: {Parse(RowsBox.SelectedItem) * Parse(ColsBox.SelectedItem)}";

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Result.ButtonRows = Parse(RowsBox.SelectedItem);
        Result.ButtonColumns = Parse(ColsBox.SelectedItem);
        Result.ButtonHeight = Parse(HeightBox.SelectedItem);
        Result.ReplacePolicy =
            ReplaceAlways.IsChecked == true ? ReplacePolicy.Always :
            ReplaceNever.IsChecked == true ? ReplacePolicy.Never :
            ReplaceOlder.IsChecked == true ? ReplacePolicy.OlderOnly :
            ReplacePolicy.Ask;
        Result.DeleteToRecycleBin = RecycleCheck.IsChecked == true;
        Result.ConfirmDelete = ConfirmCheck.IsChecked == true;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
