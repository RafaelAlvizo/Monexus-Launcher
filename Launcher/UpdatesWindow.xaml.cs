using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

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
        Summary.Text = "Checking the launcher and your games…";
        var rows = new List<Entry>();
        bool failed = false;
        using var channel = new Channel(settings, token);
        try
        {
            var updater = new LauncherUpdates(channel);
            if (!updater.IsInstalled)
                rows.Add(new("Monexus Launcher", "Development copy. Updates are available in the installed launcher."));
            else if (await updater.CheckForUpdatesAsync() is { } update)
            {
                string version = update.TargetFullRelease.Version.ToString();
                rows.Add(new("Monexus Launcher", $"Version {version} is available. The launcher will restart.", Action: "Update launcher", Version: version));
            }
            else rows.Add(new("Monexus Launcher", $"Up to date · Version {updater.CurrentVersion}"));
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
                    GameState.NotInstalled => new(game.Title, $"Version {release.Version} is available to install.", game, "Install Game"),
                    GameState.UpdateRequired => new(game.Title, $"Version {release.Version} is required to play.", game, "Update game"),
                    _ => new(game.Title, $"Up to date · Version {release.Version}", game)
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
        int available = rows.Count(row => row.Action != null && row.Action != "Install Game");
        Summary.Text = failed ? "Some checks failed. Choose Check again to retry."
            : available == 0 ? $"Checked at {DateTime.Now:t}" : available == 1 ? "1 update available" : $"{available} updates available";
        RefreshButton.IsEnabled = true;
    }

    private static string Failure(Exception error) => error switch
    {
        CryptographicException or FormatException or System.Text.Json.JsonException or System.IO.InvalidDataException =>
            "The release or installation record could not be verified.",
        _ => "Could not check for updates. Check your connection and try again."
    };

    private void OnUpdate(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: Entry { Action: not null } entry }) return;
        RequestedGame = entry.Game;
        RequestedLauncherVersion = entry.Version;
        DialogResult = true;
    }
}
