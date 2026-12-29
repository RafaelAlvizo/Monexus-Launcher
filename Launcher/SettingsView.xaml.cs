using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal partial class SettingsView : UserControl
{
    private readonly DesktopShortcut startup = new(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
    private Channel channel = null!;
    private bool changing;
    private Window Owner => Window.GetWindow(this);
    internal event Action? LanguageChanged;
    internal event Action<bool>? Copying;
    internal CancellationToken Lifetime { get; set; }

    public SettingsView() => InitializeComponent();

    internal void Refresh(Channel current)
    {
        channel = current;
        changing = true;
        try
        {
            var preferences = current.Preferences;
            Languages.SelectedIndex = preferences.Spanish ? 1 : 0;
            PlayBehavior.SelectedIndex = preferences.HideOnPlay ? 0 : 1;
            Automatic.IsChecked = preferences.AutomaticUpdates;
            InstallPath.Text = preferences.InstallFolder ?? current.GameDirectory;
            Startup.IsEnabled = true;
            try { Startup.IsChecked = startup.IsPresent(); }
            catch (Exception) { Startup.IsEnabled = false; }
        }
        finally { changing = false; }
    }

    private void OnOptionChanged(object sender, RoutedEventArgs args)
    {
        if (changing || channel == null) return;
        var before = channel.Preferences;
        var after = before with
        {
            Spanish = Languages.SelectedIndex == 1,
            HideOnPlay = PlayBehavior.SelectedIndex == 0,
            AutomaticUpdates = Automatic.IsChecked == true
        };
        try { channel.SavePreferences(after); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Refresh(channel);
            Notice(T("Couldn’t save your settings. Check folder access.", "No se pudieron guardar los ajustes. Revisa los permisos de la carpeta."));
            return;
        }
        if (before.Spanish != after.Spanish)
        {
            UseSpanish(after.Spanish);
            LanguageChanged?.Invoke();
        }
    }

    private void OnStartup(object sender, RoutedEventArgs args)
    {
        if (changing || channel == null) return;
        try
        {
            var directory = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (string.IsNullOrWhiteSpace(directory)) throw new DirectoryNotFoundException();
            startup.Set(Startup.IsChecked == true);
        }
        catch (Exception)
        {
            Refresh(channel);
            Notice(T("Windows couldn’t change the startup shortcut.", "Windows no pudo cambiar el acceso directo de inicio."));
        }
    }

    private async void OnFolder(object sender, RoutedEventArgs args)
    {
        var picker = new OpenFolderDialog
        {
            Title = T("Choose an empty folder for Sidney Harbour", "Elige una carpeta vacía para Sidney Harbour"),
            InitialDirectory = InstallPath.Text
        };
        if (picker.ShowDialog(Owner) != true || string.Equals(picker.FolderName, InstallPath.Text, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var game = LibraryGame.Load().Single(g => g.Id == LibraryGame.HarbourId);
            if (Directory.Exists(InstallPath.Text))
            {
                using var player = new GameInstallation(channel, game).RunningPlayer();
                if (player != null)
                {
                    Notice(T("Close Sidney Harbour before changing folders.", "Cierra Sidney Harbour antes de cambiar de carpeta."));
                    return;
                }
            }
            IsEnabled = false;
            Copying?.Invoke(true);
            CopyProgress.Visibility = Visibility.Visible;
            InstallPath.Text = T("Preparing the game folder…", "Preparando la carpeta del juego…");
            var next = await channel.Preferences.ChangeFolderAsync(channel, game, picker.FolderName, Lifetime);
            Lifetime.ThrowIfCancellationRequested();
            channel.SavePreferences(next);
        }
        catch (OperationCanceledException) when (Lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            Notice(T("Couldn’t switch folders. Choose an empty local folder with enough space and write access. The original installation is unchanged.",
                "No se pudo cambiar de carpeta. Elige una carpeta local vacía con espacio y permisos de escritura. La instalación original se conserva."));
        }
        finally
        {
            CopyProgress.Visibility = Visibility.Collapsed;
            Refresh(channel);
            IsEnabled = true;
            Copying?.Invoke(false);
        }
    }

    private void OnHelp(object sender, RoutedEventArgs args) => OpenLink(Owner, "https://sidney-harbour-launcher.vercel.app/#help");

    private void OnPrivacy(object sender, RoutedEventArgs args) => Notice(T(
        "The launcher saves preferences on this PC. When you sign in, the game and launcher share your account email and session. Windows protects your session token. Sign out from the profile menu on shared computers.\n\nBook and help links open in your default browser.",
        "El launcher guarda tus preferencias en esta PC. Cuando inicias sesión, el juego y el launcher comparten tu correo y sesión. Windows protege el token de sesión. Cierra la sesión desde tu perfil en equipos compartidos.\n\nLos enlaces de libros y ayuda se abren en tu navegador."), (string)FindResource("PrivacyLabel"));

    private void OnTerms(object sender, RoutedEventArgs args) => Notice(T(
        "Sidney Harbour’s Terms of Service haven’t been published yet. Book purchases take place on the store’s website and are subject to that store’s terms.",
        "Los términos del servicio de Sidney Harbour aún no se han publicado. Las compras de libros se realizan en la web de cada tienda y están sujetas a sus términos."), (string)FindResource("TermsLabel"));

    private void Notice(string text, string? title = null) =>
        MessageBox.Show(Owner, text, title ?? (string)FindResource("SettingsLabel"), MessageBoxButton.OK, MessageBoxImage.Information);

    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (!args.WidthChanged) return;
        bool stack = ActualWidth < 1110;
        Grid.SetColumnSpan(General, stack ? 3 : 1);
        Grid.SetColumn(About, stack ? 0 : 2);
        Grid.SetColumnSpan(About, stack ? 3 : 1);
        Grid.SetRow(About, stack ? 1 : 0);
        About.Margin = new Thickness(0, stack ? 24 : 2, 0, 0);
        bool compact = ActualWidth < 660;
        Panels.Margin = compact ? new(16, 24, 16, 36) : new(40, 24, 40, 44);
        General.Padding = compact ? new(22, 24, 22, 22) : new(38, 24, 38, 22);
        Languages.Width = PlayBehavior.Width = compact ? 208 : 244;
    }
}
