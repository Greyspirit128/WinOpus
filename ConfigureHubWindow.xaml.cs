using System.Windows;

namespace Opus4Net;

public partial class ConfigureHubWindow : Window
{
    public ConfigureHubWindow()
    {
        InitializeComponent();
    }

    private MainWindow? Main => Owner as MainWindow;

    private void Buttons_Click(object sender, RoutedEventArgs e)
    {
        Main?.OpenButtonEditor();
    }

    private void Drives_Click(object sender, RoutedEventArgs e)
    {
        Main?.OpenDriveEditor();
    }

    private void Colours_Click(object sender, RoutedEventArgs e)
    {
        Main?.OpenThemeEditor();
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        Main?.OpenOptions();
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        Main?.ReloadConfiguration();
    }

    private void Okay_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
