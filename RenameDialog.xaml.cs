using System.Windows;

namespace Opus4Net;

public enum RenameResult { Ok, Skip, Cancel }

public partial class RenameDialog : Window
{
    public string FromPattern { get; private set; } = "";
    public string ToPattern { get; private set; } = "";
    public RenameResult Result { get; private set; } = RenameResult.Cancel;
    public bool IsBulkMode { get; }

    public RenameDialog(string title, string from, string to, bool bulkHint = false)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        FromBox.Text = from;
        ToBox.Text = to;
        IsBulkMode = bulkHint;
        if (bulkHint)
            TitleText.Text = title + "  (first dialog applies wildcards to all)";
        Loaded += (_, _) => { ToBox.Focus(); ToBox.SelectAll(); };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        FromPattern = FromBox.Text;
        ToPattern = ToBox.Text;
        Result = RenameResult.Ok;
        DialogResult = true;
        Close();
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        Result = RenameResult.Skip;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Result = RenameResult.Cancel;
        DialogResult = false;
        Close();
    }
}
