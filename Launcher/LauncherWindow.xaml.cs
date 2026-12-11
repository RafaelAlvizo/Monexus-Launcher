using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using Velopack;

namespace SidneyHarbour;

public partial class LauncherWindow : Window
{
    private enum ActionKind { Check, Install, Update, Play }
    private readonly Channel channel;
    private readonly GameInstallation game;
    private readonly CancellationTokenSource lifetime;
    private readonly LauncherUpdates updater;
    private ActionKind next;
    private bool busy;
    private bool closing;
    private bool readingShortcut;

    internal LauncherWindow(Channel channel, CancellationTokenSource lifetime, string[] args)
    {
        InitializeComponent();
        this.channel = channel;
        this.lifetime = lifetime;
        game = new(channel);
        updater = new(channel);
        if (updater.IsInstalled)
        {
            ShortcutOption.Visibility = Visibility.Visible;
            ReadShortcut();
        }
        var initial = args switch
        {
            ["--resume-play"] => ActionKind.Play,
            ["--resume-install"] => ActionKind.Install,
            _ => ActionKind.Check
        };
        Loaded += async (_, _) => await RunAsync(initial);
    }

    private async void OnAction(object sender, RoutedEventArgs args) => await RunAsync(next);

    private void ReadShortcut()
    {
        readingShortcut = true;
        try { ShortcutOption.IsChecked = DesktopShortcut.IsPresent(); }
        catch (Exception)
        {
            ShortcutOption.IsEnabled = false;
            ShowShortcutNotice("The desktop shortcut is unavailable. You can open Sidney Harbour from Start.");
        }
        finally { readingShortcut = false; }
    }

    private void OnShortcutChanged(object sender, RoutedEventArgs args)
    {
        if (readingShortcut || !IsLoaded) return;
        try
        {
            DesktopShortcut.Set(ShortcutOption.IsChecked == true);
            ShortcutNotice.Visibility = Visibility.Collapsed;
        }
        catch (Exception)
        {
            ShowShortcutNotice("Windows could not change the desktop shortcut. You can still open Sidney Harbour from Start.");
            ReadShortcut();
        }
    }

    private void ShowShortcutNotice(string message)
    {
        ShortcutNotice.Text = message;
        ShortcutNotice.Visibility = Visibility.Visible;
    }

    private void Working(string title, string message, int? percent = null)
    {
        StatusTitle.Text = title;
        Details.Text = percent.HasValue ? $"{message}   {percent}%" : message;
        Primary.Visibility = Visibility.Collapsed;
        Meter.Visibility = Visibility.Visible;
        Meter.IsIndeterminate = percent == null;
        Meter.Value = percent ?? 0;
    }

    private void Ready(string title, string message, string label, ActionKind action)
    {
        next = action;
        StatusTitle.Text = title;
        Details.Text = message;
        Meter.Visibility = Visibility.Collapsed;
        Primary.Content = label;
        Primary.Visibility = Visibility.Visible;
        Primary.Focus();
    }

    private async Task RunAsync(ActionKind intent)
    {
        if (busy) return;
        busy = true;
        bool checking = true;
        try
        {
            Working("Checking for updates", "Checking which version you need to play…");
            // Only an installed Velopack app can apply launcher updates.
            if (updater.IsInstalled && await updater.CheckForUpdatesAsync() is { } update)
            {
                Working("Updating the launcher", "Downloading the new launcher…", 0);
                await updater.FetchAsync(update, n => Dispatcher.Invoke(() =>
                    Working("Updating the launcher", "Downloading the new launcher…", n)), lifetime.Token);
                lifetime.Token.ThrowIfCancellationRequested();
                string[] resume = intent switch
                {
                    ActionKind.Play or ActionKind.Update => ["--resume-play"],
                    ActionKind.Install => ["--resume-install"],
                    _ => []
                };
                updater.ApplyUpdatesAndRestart(update, resume);
                return;
            }
            var release = await channel.RequiredGameAsync();
            bool current = game.IsCurrent(release);
            bool firstInstall = game.Active() == null;
            if (!current && intent == ActionKind.Check)
            {
                if (firstInstall)
                    Ready("Install Sidney Harbour", $"Download the game to this computer ({release.Size / 1048576d:N0} MB). Sign in inside the game.", "Install Game", ActionKind.Install);
                else
                    Ready("A game update is required", $"Install version {release.Version} to play online. The game will open when the update is complete.", "Update Game", ActionKind.Update);
                return;
            }
            checking = false;
            if (!current)
            {
                var progress = new Progress<InstallProgress>(p => Working(p.Message,
                    p.Percent.HasValue ? $"Version {release.Version}" : "Your current game can stay open until you are ready.", p.Percent));
                await game.InstallAsync(release, progress, lifetime.Token);
            }
            if (intent is ActionKind.Play or ActionKind.Update)
            {
                game.Play(release);
                CloseAfterWork();
                return;
            }
            Ready("Ready to play", $"Version {release.Version} is up to date.", "Play", ActionKind.Play);
        }
        catch (Exception ex) when (!closing)
        {
            Log(ex);
            string message = ex switch
            {
                LowSpaceException => ex.Message,
                IOException io when (io.HResult & 0xFFFF) is 39 or 112 => "There is not enough disk space. Free some space on the game drive and choose Retry.",
                CryptographicException or InvalidDataException or JsonException or FormatException =>
                    "The release could not be verified. Choose Retry to get a fresh copy.",
                HttpRequestException or OperationCanceledException or FileNotFoundException or DirectoryNotFoundException =>
                    "The release channel could not be reached. Check your connection and choose Retry.",
                UnauthorizedAccessException => "Windows could not write the game files. Check folder access and choose Retry.",
                _ => "The operation could not finish. Close any open game, check your connection and free space, then choose Retry."
            };
            Ready(checking ? "Unable to check the required version" : "Installation could not finish", message, "Retry", intent);
        }
        catch (Exception) when (closing) { }
        finally
        {
            busy = false;
            if (closing) Close();
        }
    }

    private void Log(Exception error)
    {
        try { File.WriteAllText(Path.Combine(channel.GameDirectory, "last-error.txt"), $"{DateTimeOffset.Now:u}\n{error}"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void CloseAfterWork() => closing = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy) { closing = true; lifetime.Cancel(); e.Cancel = true; }
        base.OnClosing(e);
    }
}
