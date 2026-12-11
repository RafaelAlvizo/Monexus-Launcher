using System.Windows;

namespace SidneyHarbour;

internal partial class LauncherUpdateDialog : Window
{
    internal LauncherUpdateDialog(Window owner, string version)
    {
        InitializeComponent();
        Owner = owner;
        VersionNotice.Text = $"Monexus Launcher {version} is ready to install.";
        Loaded += (_, _) => UpdateNow.Focus();
    }

    private void OnUpdateNow(object sender, RoutedEventArgs args) => DialogResult = true;
}
