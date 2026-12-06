using System.Windows;

namespace Opus4Net;

public partial class ProgressWindow : Window
{
    public ProgressWindow(string title)
    {
        InitializeComponent();
        Title = title;
        StatusText.Text = title;
    }

    public void SetStatus(string text) => StatusText.Text = text;

    public void SetProgress(int current, int total)
    {
        if (total <= 0) return;
        double pct = (double)current / total * 100.0;
        Bar.Value = pct;
        PercentText.Text = $"{current} / {total}  ({pct:F0}%)";
    }
}
