using System.Windows;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal partial class LauncherUpdateDialog : Window
{
    internal LauncherUpdateDialog(Window owner, string version)
    {
        InitializeComponent();
        Owner = owner;
        VersionNotice.Text = T($"Monexus Launcher {version} is ready to install.", $"Monexus Launcher {version} está listo para instalar.");
        Loaded += (_, _) => UpdateNow.Focus();
    }

    private void OnUpdateNow(object sender, RoutedEventArgs args) => DialogResult = true;
}
