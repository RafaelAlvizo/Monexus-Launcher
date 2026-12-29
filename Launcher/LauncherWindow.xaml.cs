using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Velopack;

namespace SidneyHarbour;

public partial class LauncherWindow : Window
{
    private enum ActionKind { Check, Install, Play }
    private readonly Channel channel;
    private readonly CancellationTokenSource lifetime;
    private readonly LauncherUpdates updater;
    private readonly DesktopShortcut shortcut = new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    private readonly LibraryGame[] games;
    private LibraryGame lastGame;
    private ActionKind selectionIntent;
    private ActionKind next;
    private bool busy;
    private bool closing;
    private bool hasShortcut;
    private Border? flyout;
    private Button? flyoutOwner;
    private bool deferLauncherUpdate;
    private string? acceptedLauncherVersion;
    private BitmapImage? coverImage;

    internal LauncherWindow(Channel channel, CancellationTokenSource lifetime, string[] args)
    {
        InitializeComponent();
        this.channel = channel;
        this.lifetime = lifetime;
        updater = new(channel);
        var version = typeof(LauncherWindow).Assembly.GetName().Version!;
        LauncherVersion.Text = $"Launcher  {version.Major}.{version.Minor}.{version.Build}";
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        games = LibraryGame.Load();
        lastGame = games[0];
        GameList.ItemsSource = games;
        var requested = args.Length == 2 ? games.FirstOrDefault(item => item.Id == args[1]) : null;
        GameList.SelectedItem = requested ?? games[0];
        var initial = (args.Length == 1 || requested != null ? args.FirstOrDefault() : null) switch
        {
            "--resume-play" => ActionKind.Play,
            "--resume-install" => ActionKind.Install,
            _ => ActionKind.Check
        };
        Loaded += async (_, _) =>
        {
            Reveal(PageBody);
            await RunAsync(initial);
        };
    }

    private async void OnAction(object sender, RoutedEventArgs args) => await RunAsync(next);

    private void OnBrowse(object sender, RoutedEventArgs args)
    {
        Dismiss();
        if (busy) return;
        BrowsePage.Refresh(channel, games);
        GameList.SelectedIndex = -1;
        DetailPage.Visibility = Visibility.Collapsed;
        BrowsePage.Visibility = Visibility.Visible;
        Reveal(BrowsePage);
    }

    private void OnBrowseGameChosen(LibraryGame game) => GameList.SelectedItem = game;

    private async void OnUpdates(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        Dismiss();
        var window = new UpdatesWindow(this, channel.Settings, games, lastGame);
        if (window.ShowDialog() != true)
        {
            if (window.SelectedRelease is { } result) ShowRelease(result.Release, result.State);
            return;
        }
        if (window.RequestedLauncherVersion is { } version)
        {
            deferLauncherUpdate = false;
            acceptedLauncherVersion = version;
        }
        // An update requested here installs the game without starting it.
        var intent = window.RequestedGame == null ? ActionKind.Check : ActionKind.Install;
        var target = window.RequestedGame ?? lastGame;
        if (Equals(GameList.SelectedItem, target))
            await RunAsync(intent);
        else
        {
            selectionIntent = intent;
            GameList.SelectedItem = target;
        }
    }

    private void OnGameClick(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: LibraryGame game } || busy) return;
        GameList.SelectedItem = game;
        DetailPage.ScrollToTop();
    }

    private async void OnGameSelected(object sender, SelectionChangedEventArgs args)
    {
        if (GameList.SelectedItem is not LibraryGame selected) return;
        lastGame = selected;
        var intent = selectionIntent;
        selectionIntent = ActionKind.Check;
        BrowsePage.Visibility = Visibility.Collapsed;
        DetailPage.Visibility = Visibility.Visible;
        DetailPage.ScrollToTop();
        bool harbour = selected.Id == LibraryGame.HarbourId;
        HarbourLogo.Visibility = ProfileButton.Visibility = WhatsNew.Visibility = News.Visibility =
            harbour ? Visibility.Visible : Visibility.Collapsed;
        GameTitle.Visibility = harbour ? Visibility.Collapsed : Visibility.Visible;
        GameTitle.Text = selected.Title;
        Tagline.Text = selected.Description;
        ArtworkList.ItemsSource = selected.Gallery;
        ArtworkButton.IsHitTestVisible = ArtworkButton.Focusable = selected.Gallery is { Length: > 1 };
        ShowCover(selected.Gallery?.FirstOrDefault()?.ImageUri ?? selected.Thumbnail);
        if (IsLoaded) await RunAsync(intent);
    }

    private void OnArtwork(object sender, RoutedEventArgs args) => ToggleMenu(GalleryMenu, ArtworkButton);

    private void OnArtworkSelected(object sender, RoutedEventArgs args)
    {
        Dismiss();
        if (sender is Button { DataContext: GameArtwork artwork }) ShowCover(artwork.ImageUri);
    }

    private void ShowCover(Uri? imageUri)
    {
        var old = CoverLayer.Background;
        PreviousCover.BeginAnimation(OpacityProperty, null);
        PreviousCover.Background = old;
        coverImage = imageUri == null ? null : new BitmapImage(imageUri);
        UpdateCoverBrush();
        if (IsLoaded && MotionEnabled && old != null)
            PreviousCover.BeginAnimation(OpacityProperty, Transition(1, 0, 240));
    }

    private void OnHeroSizeChanged(object sender, SizeChangedEventArgs args) => UpdateCoverBrush();

    private void UpdateCoverBrush()
    {
        if (coverImage == null || coverImage.Width >= coverImage.Height * 1.5 || Hero.ActualHeight <= 0)
        {
            CoverLayer.Background = coverImage == null ? null : new ImageBrush(coverImage)
            {
                Stretch = Stretch.UniformToFill,
                // Keep the clock tower and lighthouse on the horizon of the wide banner.
                Viewbox = coverImage.UriSource.AbsolutePath == "/Assets/Sunset.png"
                    ? new Rect(0, 0.249, 1, 0.7015) : new Rect(0, 0, 1, 1)
            };
            return;
        }
        // Keep the complete illustration in frame and blend its edge into the title area.
        var frame = new Rect(0, 0, Hero.ActualWidth, Hero.ActualHeight);
        double width = Math.Min(frame.Width, frame.Height * coverImage.Width / coverImage.Height);
        var picture = new Rect(frame.Right - width, 0, width, width * coverImage.Height / coverImage.Width);
        var edge = new LinearGradientBrush(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0.22, 0));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRectangle((Brush)FindResource("Rail"), null, frame);
            context.PushOpacityMask(edge);
            context.DrawImage(coverImage, picture);
            context.Pop();
        }
        CoverLayer.Background = new DrawingBrush(drawing);
    }

    private static bool MotionEnabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    private static DoubleAnimation Transition(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
        };

    private static void Reveal(UIElement element)
    {
        if (!MotionEnabled) return;
        var offset = new TranslateTransform();
        element.RenderTransform = offset;
        offset.BeginAnimation(TranslateTransform.YProperty, Transition(7, 0, 220));
        element.BeginAnimation(OpacityProperty, Transition(0.65, 1, 200));
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs args)
    {
        Dismiss();
        double radius = WindowState == WindowState.Maximized ? 0 : 16;
        Frame.Clip = new RectangleGeometry(new Rect(args.NewSize), radius, radius);
        Hero.Height = Math.Clamp(Math.Min((ActualWidth - 92) * 468 / 1188, ActualHeight * 0.65), 300, 540);
        bool compact = ActualWidth < 760;
        Grid.SetColumnSpan(StatusBlock, compact ? 2 : 1);
        Grid.SetRow(GameOptions, compact ? 1 : 0);
        Grid.SetColumn(GameOptions, compact ? 0 : 1);
        GameOptions.Margin = compact ? new Thickness(0, 16, 0, 0) : new Thickness(20, 0, 0, 0);
        GameOptions.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private void OnMinimize(object sender, RoutedEventArgs args) => SystemCommands.MinimizeWindow(this);
    private void OnClose(object sender, RoutedEventArgs args) => Close();

    private void OnWhatsNew(object sender, RoutedEventArgs args)
    {
        DetailPage.ScrollToVerticalOffset(News.PatchHeader.TranslatePoint(new Point(), PageBody).Y);
    }

    private void OnComingSoon(object sender, RoutedEventArgs args)
    {
        var button = (Button)sender;
        SoonTitle.Text = button.Tag.ToString();
        ToggleMenu(SoonMenu, button);
    }

    private void OnProfile(object sender, RoutedEventArgs args)
    {
        RefreshProfile();
        ToggleMenu(ProfileMenu, ProfileButton);
    }

    private void OnActivated(object? sender, EventArgs args) => RefreshProfile();

    private void RefreshProfile()
    {
        var player = PlayerProfile.Load(HarbourAccount.SessionPath);
        PlayerName.Text = player?.Nametag ?? "Sign in";
        SessionAction.Content = player == null ? "Sign in" : "Sign out";
        ProfileInfo.Text = player == null
            ? "Sign in once here to open Sidney Harbour with your account, or sign in inside the game."
            : string.Join("\n", new[] { player.Motto, player.StatsSnapshot is { } stats
                ? $"Day {stats.Day} · Friends {stats.Friends} · Houses {stats.Houses}" : null,
                "Manage your account in Sidney Harbour." }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    private void OnSession(object sender, RoutedEventArgs args)
    {
        if (busy) { ProfileInfo.Text = "Wait for the launcher to finish and try again."; return; }
        try
        {
            // A standalone release also owns the shared session, even outside the launcher's install folder.
            var game = games.First(g => g.Id == LibraryGame.HarbourId);
            var running = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game.Executable));
            foreach (var process in running) process.Dispose();
            if (running.Length > 0) { ProfileInfo.Text = "Manage your account inside the game while it is running."; return; }
            if (PlayerProfile.Load(HarbourAccount.SessionPath) != null)
                HarbourAccount.SignOut(HarbourAccount.SessionPath);
            else
            {
                Dismiss();
                new SignInWindow { Owner = this }.ShowDialog();
            }
            Dismiss();
            RefreshProfile();
        }
        catch (Exception) { ProfileInfo.Text = "Windows could not update this session. Try signing in inside the game."; }
    }

    private void OnGameOptions(object sender, RoutedEventArgs args)
    {
        ReadShortcut();
        ToggleMenu(OptionsMenu, GameOptions);
    }

    private void ToggleMenu(Border menu, Button owner)
    {
        bool close = flyoutOwner == owner;
        Dismiss();
        if (close) return;
        flyoutOwner = owner;
        flyout = menu;
        if (owner == GameOptions) owner.Tag = "Open";
        menu.Visibility = Visibility.Visible;
        menu.Measure(new Size(ActualWidth, ActualHeight));
        var origin = owner.TranslatePoint(new Point(), Flyouts);
        var size = menu.DesiredSize;
        double x = origin.X + owner.ActualWidth - size.Width;
        double y = origin.Y + owner.ActualHeight + 8;
        if (menu == OptionsMenu)
        {
            if (origin.Y - size.Height - 8 >= 52) y = origin.Y - size.Height - 8;
            if (owner.HorizontalAlignment == HorizontalAlignment.Left) x = origin.X;
        }
        if (menu == SoonMenu)
        {
            x = 100;
            y = origin.Y + (owner.ActualHeight - size.Height) / 2;
        }
        if (menu == GalleryMenu) x = origin.X + (owner.ActualWidth - size.Width) / 2;
        Canvas.SetLeft(menu, Math.Clamp(x, 8, Math.Max(8, ActualWidth - size.Width - 8)));
        Canvas.SetTop(menu, Math.Clamp(y, 52, Math.Max(52, ActualHeight - size.Height - 8)));
        if (menu == OptionsMenu || menu == GalleryMenu)
            menu.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void Dismiss()
    {
        if (flyout == null) return;
        if (flyout.IsKeyboardFocusWithin) flyoutOwner?.Focus();
        flyout.Visibility = Visibility.Collapsed;
        GameOptions.Tag = null;
        flyout = null;
        flyoutOwner = null;
    }

    private void OnDismiss(object? sender, EventArgs args) => Dismiss();

    private void OnPreviewClick(object sender, MouseButtonEventArgs args)
    {
        if (flyout is { IsMouseOver: false } && flyoutOwner is { IsMouseOver: false }) Dismiss();
    }

    private void OnPreviewKey(object sender, KeyEventArgs args)
    {
        if (flyout == null) return;
        if (args.Key == Key.Escape)
        {
            Dismiss();
            args.Handled = true;
        }
        else if (args.Key == Key.Tab && !flyout.IsKeyboardFocusWithin) Dismiss();
    }

    private void OnPageScroll(object sender, ScrollChangedEventArgs args)
    {
        if (args.VerticalChange != 0) Dismiss();
    }

    private void ReadShortcut()
    {
        try
        {
            hasShortcut = shortcut.IsPresent();
            ShortcutText.Text = hasShortcut ? "Remove Desktop Shortcut" : "Add Desktop Shortcut";
            ShortcutOption.IsEnabled = true;
        }
        catch (Exception)
        {
            ShortcutOption.IsEnabled = false;
            ShortcutText.Text = "Shortcut unavailable";
        }
    }

    private void OnShortcutChanged(object sender, RoutedEventArgs args)
    {
        Dismiss();
        try
        {
            shortcut.Set(!hasShortcut);
            ShowShortcutNotice(hasShortcut ? "Desktop shortcut removed." : "Desktop shortcut added.");
        }
        catch (Exception)
        {
            ShowShortcutNotice("Windows could not change the desktop shortcut. You can still open Sidney Harbour from Start.");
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
        ProgressLabel.Text = percent.HasValue ? $"{title}  {percent}%" : title;
        Details.Text = percent.HasValue ? $"{message}   {percent}%" : message;
        Primary.Visibility = Visibility.Collapsed;
        Pending.Visibility = Visibility.Visible;
        Meter.IsIndeterminate = percent == null;
        Meter.Value = percent ?? 0;
    }

    private void Ready(string title, string message, string label, ActionKind action)
    {
        next = action;
        Primary.Tag = FindResource(label == "Retry" ? "UpdateIcon" : action == ActionKind.Install ? "DownloadIcon" : "PlayIcon");
        StatusTitle.Text = title;
        Details.Text = message;
        Pending.Visibility = Visibility.Collapsed;
        Meter.IsIndeterminate = false;
        Primary.Content = label;
        Primary.Visibility = Visibility.Visible;
        Reveal(ActionCard);
        if (DetailPage.VerticalOffset == 0 && !GameList.IsKeyboardFocusWithin && flyout == null) Primary.Focus();
    }

    private async Task<UpdateInfo?> ChooseLauncherUpdateAsync()
    {
        if (!updater.IsInstalled || deferLauncherUpdate) return null;
        var update = await updater.CheckForUpdatesAsync();
        lifetime.Token.ThrowIfCancellationRequested();
        if (update == null) return null;

        string version = update.TargetFullRelease.Version.ToString();
        if (acceptedLauncherVersion == version) return update;
        if (new LauncherUpdateDialog(this, version).ShowDialog() == true)
        {
            acceptedLauncherVersion = version;
            return update;
        }
        deferLauncherUpdate = true;
        return null;
    }

    private static string DownloadDetails(GameRelease release)
    {
        long needed = GameInstallation.RequiredSpace(release);
        double freeGB = Math.Ceiling(needed / 1073741824d * 10) / 10;
        return FormattableString.Invariant($"Version {release.Version} · {release.Size / 1048576d:N0} MB · needs {freeGB:0.#} GB free");
    }

    private void ShowRelease(GameRelease release, GameState state)
    {
        switch (state)
        {
            case GameState.NotInstalled:
                Ready($"Install {lastGame.Title}", DownloadDetails(release), "Install Game", ActionKind.Install);
                break;
            case GameState.UpdateRequired:
                Ready("Update Required to Play", DownloadDetails(release), "Play", ActionKind.Play);
                break;
            case GameState.Current:
                Ready("Ready to play", $"Version {release.Version} is up to date.", "Play", ActionKind.Play);
                break;
        }
    }

    private async Task RunAsync(ActionKind intent)
    {
        if (busy || GameList.SelectedItem is not LibraryGame selected) return;
        busy = true;
        GameList.IsEnabled = BrowseNav.IsEnabled = GameOptions.IsEnabled = false;
        var game = new GameInstallation(channel, selected);
        bool checking = true;
        try
        {
            Working("Checking for updates", "Checking which version you need to play…");
            if (await ChooseLauncherUpdateAsync() is { } update)
            {
                checking = false;
                Working("Updating the launcher", "Downloading the new launcher…", 0);
                await updater.FetchAsync(update, n => Dispatcher.Invoke(() =>
                    Working("Updating the launcher", "Downloading the new launcher…", n)), lifetime.Token);
                lifetime.Token.ThrowIfCancellationRequested();
                string[] resume = intent switch
                {
                    ActionKind.Play => ["--resume-play", selected.Id],
                    ActionKind.Install => ["--resume-install", selected.Id],
                    _ => ["--resume-check", selected.Id]
                };
                updater.ApplyUpdatesAndRestart(update, resume);
                return;
            }
            var release = await channel.RequiredGameAsync(selected);
            var state = game.StateFor(release);
            if (intent == ActionKind.Check)
            {
                ShowRelease(release, state);
                return;
            }
            checking = false;
            if (state != GameState.Current)
            {
                var progress = new Progress<InstallProgress>(p => Working(p.Message,
                    p.Percent.HasValue ? $"Version {release.Version}" : "Your current game can stay open until you are ready.", p.Percent));
                await game.InstallAsync(release, progress, lifetime.Token);
            }
            if (intent == ActionKind.Play)
            {
                game.Play(release);
            }
            ShowRelease(release, GameState.Current);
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
            GameList.IsEnabled = BrowseNav.IsEnabled = GameOptions.IsEnabled = true;
            if (closing) Close();
        }
    }

    private void Log(Exception error)
    {
        try { File.WriteAllText(Path.Combine(channel.GameDirectory, "last-error.txt"), $"{DateTimeOffset.Now:u}\n{error}"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy) { closing = true; lifetime.Cancel(); e.Cancel = true; }
        base.OnClosing(e);
    }
}
