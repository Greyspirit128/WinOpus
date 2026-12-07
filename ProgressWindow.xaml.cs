using System.ComponentModel;
using System.Windows;
using Opus4Net.Core;

namespace Opus4Net;

public partial class ProgressWindow : Window
{
    private readonly CancellationTokenSource _cts = new();
    private bool _finished;

    public ProgressWindow(string title)
    {
        InitializeComponent();
        Title = title;
        StatusText.Text = title;
    }

    /// <summary>Cancelled when the user presses Abort (or Esc, or closes the window).</summary>
    public CancellationToken Token => _cts.Token;

    public void SetStatus(string text) => StatusText.Text = text;

    /// <summary>Progress in bytes (or items). A total of 0 shows an indeterminate bar.</summary>
    public void Report(string status, long done, long total)
    {
        if (!string.IsNullOrEmpty(status)) StatusText.Text = status;
        if (total <= 0)
        {
            Bar.IsIndeterminate = true;
            PercentText.Text = "";
            return;
        }
        Bar.IsIndeterminate = false;
        double pct = Math.Clamp((double)done / total * 100.0, 0, 100);
        Bar.Value = pct;
        PercentText.Text = total > 10_000
            ? $"{FileOps.Format(done)} / {FileOps.Format(total)}  ({pct:F0}%)"
            : $"{done} / {total}  ({pct:F0}%)";
    }

    /// <summary>Closes the window once the job is over (without treating it as an abort).</summary>
    public void Finish()
    {
        _finished = true;
        Close();
    }

    private void Abort_Click(object sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        AbortButton.IsEnabled = false;
        StatusText.Text = "Aborting…";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            // Closing mid-job = abort; the job closes the window when it stops.
            e.Cancel = true;
            Abort_Click(this, new RoutedEventArgs());
        }
        base.OnClosing(e);
    }
}
