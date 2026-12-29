using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal partial class UpdatesWindow : Window
{
    private sealed record Entry(string Title, string Status, LibraryGame? Game = null, string? Action = null, string? Version = null)
    {
        public string Id => Game?.Id ?? "UpdateLauncher";
        public Uri? Art => Game?.Thumbnail;
        public string Glyph => Game == null ? "\uE8B6" : "\uE7FC";
    }

    private readonly ChannelSettings settings;
    private readonly LibraryGame[] games;
    private readonly LibraryGame selected;
    private readonly CancellationTokenSource lifetime = new();
    internal LibraryGame? RequestedGame { get; private set; }
    internal string? RequestedLauncherVersion { get; private set; }
    internal bool? LauncherUpdateAvailable { get; private set; }
    internal (GameRelease Release, GameState State)? SelectedRelease { get; private set; }

    internal UpdatesWindow(Window owner, ChannelSettings settings, LibraryGame[] games, LibraryGame selected)
    {
        InitializeComponent();
        Owner = owner;
        this.settings = settings;
        this.games = games;
        this.selected = selected;
        Loaded += async (_, _) => await RefreshAsync();
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private async void OnRefresh(object sender, RoutedEventArgs args) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        RefreshButton.IsEnabled = false;
        var token = lifetime.Token;
        Rows.ItemsSource = null;
        SelectedRelease = null;
        LauncherUpdateAvailable = null;
        Summary.Text = T("Checking the launcher and your games…", "Comprobando el launcher y tus juegos…");
        var rows = new List<Entry>();
        bool failed = false;
        using var channel = new Channel(settings, token);
        try
        {
            var updater = new LauncherUpdates(channel);
            if (!updater.IsInstalled)
                rows.Add(new("Monexus Launcher", T("Development copy. Updates are available in the installed launcher.", "Versión portátil. Para actualizar el launcher usa la aplicación instalada.")));
            else if (await updater.CheckForUpdatesAsync() is { } update)
            {
                LauncherUpdateAvailable = true;
                string version = update.TargetFullRelease.Version.ToString();
                rows.Add(new("Monexus Launcher", T($"Version {version} is available. The launcher will restart.", $"La versión {version} está disponible. El launcher se reiniciará."), Action: T("Update launcher", "Actualizar launcher"), Version: version));
            }
            else
            {
                LauncherUpdateAvailable = false;
                rows.Add(new("Monexus Launcher", T($"Up to date · Version {updater.CurrentVersion}", $"Al día · Versión {updater.CurrentVersion}")));
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            failed = true;
            rows.Add(new("Monexus Launcher", Failure(ex)));
        }
        catch (Exception) when (token.IsCancellationRequested) { return; }

        foreach (var game in games)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                var installation = new GameInstallation(channel, game);
                if (game != selected && installation.Active() == null) continue;
                var release = await channel.RequiredGameAsync(game);
                var state = installation.StateFor(release);
                if (game == selected) SelectedRelease = (release, state);
                rows.Add(state switch
                {
                    GameState.NotInstalled => new(game.Title, T($"Version {release.Version} is available to install.", $"La versión {release.Version} está disponible para instalar."), game, T("Install Game", "Instalar juego")),
                    GameState.UpdateRequired => new(game.Title, T($"Version {release.Version} is required to play.", $"Necesitas la versión {release.Version} para jugar."), game, T("Update game", "Actualizar juego")),
                    _ => new(game.Title, T($"Up to date · Version {release.Version}", $"Al día · Versión {release.Version}"), game)
                });
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                failed = true;
                rows.Add(new(game.Title, Failure(ex), game));
            }
            catch (Exception) when (token.IsCancellationRequested) { return; }
        }
        if (token.IsCancellationRequested) return;
        Rows.ItemsSource = rows;
        int available = rows.Count(row => row.Action != null && row.Action != T("Install Game", "Instalar juego"));
        Summary.Text = failed ? T("Some checks failed. Choose Check again to retry.", "Algunas comprobaciones fallaron. Pulsa Volver a buscar.")
            : available == 0 ? T($"Checked at {DateTime.Now:t}", $"Comprobado a las {DateTime.Now:t}") : available == 1 ? T("1 update available", "1 actualización disponible") : T($"{available} updates available", $"{available} actualizaciones disponibles");
        RefreshButton.IsEnabled = true;
    }

    private static string Failure(Exception error) => error switch
    {
        CryptographicException or FormatException or System.Text.Json.JsonException or System.IO.InvalidDataException =>
            T("The release or installation record could not be verified.", "No se pudo verificar la versión o la instalación."),
        _ => T("Could not check for updates. Check your connection and try again.", "No se pudo buscar actualizaciones. Verifica tu conexión e inténtalo de nuevo.")
    };

    private void OnUpdate(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: Entry { Action: not null } entry }) return;
        RequestedGame = entry.Game;
        RequestedLauncherVersion = entry.Version;
        DialogResult = true;
    }
}
