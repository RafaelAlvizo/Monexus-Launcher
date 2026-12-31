using System.ComponentModel;
using System.Diagnostics;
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
using static SidneyHarbour.Ui;

namespace SidneyHarbour;

public partial class LauncherWindow : Window
{
    private enum ActionKind { Check, Install, Play }
    private readonly Channel channel;
    private readonly CancellationTokenSource lifetime;
    private readonly LauncherUpdates updater;
    private readonly DesktopShortcut shortcut = new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    private readonly LibraryGame[] games;
    private CancellationTokenSource? playerWatch;
    private LibraryGame lastGame;
    private ActionKind selectionIntent;
    private ActionKind next;
    private bool busy;
    private bool closing;
    private bool hasShortcut;
    private bool? launcherUpdateAvailable;
    private Border? flyout;
    private Button? flyoutOwner;
    private bool deferLauncherUpdate;
    private string? acceptedLauncherVersion;
    private BitmapImage? coverImage;

    internal LauncherWindow(Channel channel, CancellationTokenSource lifetime, string[] args)
    {
        UseSpanish(channel.Preferences.Spanish);
        InitializeComponent();
        this.channel = channel;
        this.lifetime = lifetime;
        updater = new(channel);
        var version = typeof(LauncherWindow).Assembly.GetName().Version!;
        LauncherVersion.Text = $"Launcher {version.Major}.{version.Minor}.{version.Build}";
        Preferences.Version.Text = LauncherVersion.Text;
        Preferences.Lifetime = lifetime.Token;
        Preferences.CheckUpdates.Click += OnUpdates;
        Preferences.Copying += SetBusy;
        Preferences.LanguageChanged += () =>
        {
            Library.Refresh();
            RefreshProfile();
            RefreshUpdateStatus();
        };
        Library.Profile.Click += OnProfile;
        Library.Jump += offset => ExtraPage.ScrollToVerticalOffset(offset);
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
            await RunAsync(initial, startup: true);
        };
    }

    private async void OnAction(object sender, RoutedEventArgs args)
    {
        if (Primary.IsEnabled) await RunAsync(next);
    }

    private void OnBrowse(object sender, RoutedEventArgs args)
    {
        Dismiss();
        if (busy) return;
        playerWatch?.Cancel();
        ShowExtra(null);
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
        bool confirmed = window.ShowDialog() == true;
        launcherUpdateAvailable = window.LauncherUpdateAvailable;
        RefreshUpdateStatus();
        if (!confirmed)
        {
            if (Equals(GameList.SelectedItem, lastGame) && window.SelectedRelease is { } result) ShowRelease(result.Release, result.State);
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
        ShowExtra(null);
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
        Tagline.Text = harbour ? T(selected.Description, "Tu pueblo junto al mar, en línea.") : selected.Description;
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
    private void OnToggleMaximize(object sender, RoutedEventArgs args)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void OnClose(object sender, RoutedEventArgs args) => Close();

    private void OnWhatsNew(object sender, RoutedEventArgs args)
    {
        DetailPage.ScrollToVerticalOffset(News.PatchHeader.TranslatePoint(new Point(), PageBody).Y);
    }

    private void OnNavigate(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        Dismiss();
        playerWatch?.Cancel();
        GameList.SelectedIndex = -1;
        BrowsePage.Visibility = DetailPage.Visibility = Visibility.Collapsed;
        ShowExtra((Button)sender);
        if (sender == Books)
        {
            Library.Start.IsChecked = true;
            RefreshProfile();
        }
        else
        {
            Preferences.Refresh(channel);
            RefreshUpdateStatus();
        }
        ExtraPage.ScrollToTop();
        ExtraPage.Focus();
        Reveal(ExtraPage);
    }

    private void ShowExtra(Button? page)
    {
        ExtraPage.Visibility = page == null ? Visibility.Collapsed : Visibility.Visible;
        Preferences.Visibility = page == Settings ? Visibility.Visible : Visibility.Collapsed;
        Library.Visibility = page == Books ? Visibility.Visible : Visibility.Collapsed;
        Settings.Background = (Brush)FindResource(page == Settings ? "Ice" : "Tile");
        Books.Background = (Brush)FindResource(page == Books ? "Ice" : "Tile");
        TitleRow.Height = new GridLength(page == null ? 52 : 40);
        Sidebar.Margin = new Thickness(0, page == null ? 0 : 12, 0, 0);
    }

    private void RefreshUpdateStatus()
    {
        Preferences.Status.Text = !updater.IsInstalled ? T("Standalone copy", "Versión portátil")
            : launcherUpdateAvailable switch
            {
                true => T("Update available", "Actualización disponible"),
                false => T("Up to date", "Al día"),
                _ => T("Not checked", "Sin comprobar")
            };
    }

    private void OnProfile(object sender, RoutedEventArgs args)
    {
        RefreshProfile();
        ToggleMenu(ProfileMenu, (Button)sender);
    }

    private void OnActivated(object? sender, EventArgs args) => RefreshProfile();

    private void RefreshProfile()
    {
        var player = PlayerProfile.Load(HarbourAccount.SessionPath);
        PlayerName.Text = player?.Nametag ?? T("Sign in", "Iniciar sesión");
        Library.ProfileName.Text = player?.Nametag ?? T("Log In or Sign Up", "Entrar o registrarse");
        SessionAction.Content = player == null ? T("Sign in", "Iniciar sesión") : T("Sign out", "Cerrar sesión");
        ProfileInfo.Text = player == null
            ? T("Sign in here or inside the game. Open Sidney Harbour to create a new account.", "Inicia sesión aquí o en el juego. Abre Sidney Harbour para crear una cuenta.")
            : string.Join("\n", new[] { player.Motto, player.StatsSnapshot is { } stats
                ? T($"Day {stats.Day} · Friends {stats.Friends} · Houses {stats.Houses}", $"Día {stats.Day} · Amigos {stats.Friends} · Casas {stats.Houses}") : null,
                T("Manage your account in Sidney Harbour.", "Administra tu cuenta en Sidney Harbour.") }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    private void OnSession(object sender, RoutedEventArgs args)
    {
        if (busy) { ProfileInfo.Text = T("Wait for the launcher to finish and try again.", "Espera a que termine el launcher y vuelve a intentarlo."); return; }
        try
        {
            // A standalone release also owns the shared session, even outside the launcher's install folder.
            var game = games.First(g => g.Id == LibraryGame.HarbourId);
            var running = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game.Executable));
            foreach (var process in running) process.Dispose();
            if (running.Length > 0) { ProfileInfo.Text = T("Manage your account inside the game while it is running.", "Administra tu cuenta dentro del juego mientras esté abierto."); return; }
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
        catch (Exception) { ProfileInfo.Text = T("Windows could not update this session. Try signing in inside the game.", "Windows no pudo actualizar la sesión. Intenta iniciar sesión dentro del juego."); }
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
            ShortcutText.Text = hasShortcut ? T("Remove Desktop Shortcut", "Quitar acceso directo") : T("Add Desktop Shortcut", "Añadir acceso directo");
            ShortcutOption.IsEnabled = true;
        }
        catch (Exception)
        {
            ShortcutOption.IsEnabled = false;
            ShortcutText.Text = T("Shortcut unavailable", "Acceso directo no disponible");
        }
    }

    private void OnShortcutChanged(object sender, RoutedEventArgs args)
    {
        Dismiss();
        try
        {
            shortcut.Set(!hasShortcut);
            ShowShortcutNotice(hasShortcut ? T("Desktop shortcut removed.", "Acceso directo eliminado.") : T("Desktop shortcut added.", "Acceso directo creado."));
        }
        catch (Exception)
        {
            ShowShortcutNotice(T("Windows could not change the desktop shortcut. You can still open Sidney Harbour from Start.", "Windows no pudo cambiar el acceso directo. Puedes abrir Sidney Harbour desde Inicio."));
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
        Primary.IsEnabled = false;
        Primary.Visibility = Visibility.Collapsed;
        Pending.Visibility = Visibility.Visible;
        Meter.IsIndeterminate = percent == null;
        Meter.Value = percent ?? 0;
    }

    private void Ready(string title, string message, string label, ActionKind action, bool enabled = true)
    {
        next = action;
        Primary.Tag = FindResource(label == T("Retry", "Reintentar") ? "UpdateIcon" : action == ActionKind.Install ? "DownloadIcon" : "PlayIcon");
        StatusTitle.Text = title;
        Details.Text = message;
        Pending.Visibility = Visibility.Collapsed;
        Meter.IsIndeterminate = false;
        Primary.Content = label;
        Primary.IsEnabled = enabled;
        Primary.Visibility = Visibility.Visible;
        Reveal(ActionCard);
        if (enabled && DetailPage.VerticalOffset == 0 && !GameList.IsKeyboardFocusWithin && flyout == null) Primary.Focus();
    }

    private async Task<UpdateInfo?> ChooseLauncherUpdateAsync()
    {
        if (!updater.IsInstalled || deferLauncherUpdate ||
            (!channel.Preferences.AutomaticUpdates && acceptedLauncherVersion == null)) return null;
        launcherUpdateAvailable = null;
        var update = await updater.CheckForUpdatesAsync();
        launcherUpdateAvailable = update != null;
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
        if (Spanish) return $"Versión {release.Version} · {release.Size / 1048576d:N0} MB · requiere {freeGB:0.#} GB libres";
        return FormattableString.Invariant($"Version {release.Version} · {release.Size / 1048576d:N0} MB · needs {freeGB:0.#} GB free");
    }

    private void ShowRelease(GameRelease release, GameState state, Process? launched = null)
    {
        playerWatch?.Cancel();
        switch (state)
        {
            case GameState.NotInstalled:
                Ready(T($"Install {lastGame.Title}", $"Instalar {lastGame.Title}"), DownloadDetails(release), T("Install Game", "Instalar juego"), ActionKind.Install);
                break;
            case GameState.UpdateRequired:
                Ready(T("Update Required to Play", "Actualización necesaria para jugar"), DownloadDetails(release), T("Play", "Jugar"), ActionKind.Play);
                break;
            case GameState.Current:
                var player = launched ?? new GameInstallation(channel, lastGame).RunningPlayer();
                if (player == null)
                    Ready(T("Ready to play", "Listo para jugar"), T($"Version {release.Version} is up to date.", $"Versión {release.Version} al día."), T("Play", "Jugar"), ActionKind.Play);
                else
                    _ = WatchPlayerAsync(player, release, launched != null);
                break;
        }
    }

    private async Task WatchPlayerAsync(Process player, GameRelease release, bool starting)
    {
        using var watch = new CancellationTokenSource();
        playerWatch = watch;
        bool hiddenForGame = false;
        try
        {
            if (starting)
            {
                // Unity can take several seconds to create its window. A windowless player
                // still counts as running after the startup grace period.
                var elapsed = Stopwatch.StartNew();
                do
                {
                    await Task.Delay(200, watch.Token);
                    watch.Token.ThrowIfCancellationRequested();
                    player.Refresh();
                    if (player.HasExited)
                    {
                        Ready(T("Game could not start", "No se pudo iniciar el juego"), T($"{lastGame.Title} closed before opening. Choose Retry to start it again.", $"{lastGame.Title} se cerró antes de abrirse. Pulsa Reintentar."), T("Retry", "Reintentar"), ActionKind.Play);
                        return;
                    }
                }
                while (elapsed.Elapsed < TimeSpan.FromSeconds(30) && player.MainWindowHandle == IntPtr.Zero);
            }

            Ready(T("Game running", "Juego en curso"), T($"{lastGame.Title} is open.", $"{lastGame.Title} está abierto."), T("Running", "En curso"), ActionKind.Play, enabled: false);
            if (starting && channel.Preferences.HideOnPlay && player.MainWindowHandle != IntPtr.Zero)
            {
                hiddenForGame = true;
                Hide();
            }
            await player.WaitForExitAsync(watch.Token);
            watch.Token.ThrowIfCancellationRequested();
            Ready(T("Ready to play", "Listo para jugar"), T($"Version {release.Version} is up to date.", $"Versión {release.Version} al día."), T("Play", "Jugar"), ActionKind.Play);
        }
        catch (OperationCanceledException) when (watch.IsCancellationRequested) { }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log(ex);
            Ready(T("Unable to check the game", "No se pudo comprobar el juego"), T("Choose Retry to check whether the game is still running.", "Pulsa Reintentar para comprobar si el juego sigue abierto."), T("Retry", "Reintentar"), ActionKind.Check);
        }
        finally
        {
            player.Dispose();
            if (playerWatch == watch) playerWatch = null;
            if (hiddenForGame && !closing && !watch.IsCancellationRequested)
            {
                Show();
                Activate();
                RefreshProfile();
            }
        }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        GameList.IsEnabled = BrowseNav.IsEnabled = GameOptions.IsEnabled = Books.IsEnabled = Settings.IsEnabled = !value;
        if (!busy && closing) Close();
    }

    private async Task RunAsync(ActionKind intent, bool startup = false)
    {
        if (busy || GameList.SelectedItem is not LibraryGame selected) return;
        SetBusy(true);
        playerWatch?.Cancel();
        var game = new GameInstallation(channel, selected);
        bool checking = true;
        bool launching = false;
        try
        {
            if (intent == ActionKind.Play)
                Working(T("Starting game", "Iniciando juego"), T("Checking for updates…", "Buscando actualizaciones…"));
            else
                Working(T("Checking for updates", "Buscando actualizaciones"), T("Checking which version you need to play…", "Comprobando qué versión necesitas para jugar…"));
            if (await ChooseLauncherUpdateAsync() is { } update)
            {
                checking = false;
                Working(T("Updating the launcher", "Actualizando el launcher"), T("Downloading the new launcher…", "Descargando el nuevo launcher…"), 0);
                await updater.FetchAsync(update, n => Dispatcher.Invoke(() =>
                    Working(T("Updating the launcher", "Actualizando el launcher"), T("Downloading the new launcher…", "Descargando el nuevo launcher…"), n)), lifetime.Token);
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
            if (startup && intent == ActionKind.Check && channel.Preferences.AutomaticUpdates && state == GameState.UpdateRequired)
            {
                using var running = game.RunningPlayer();
                if (running == null) intent = ActionKind.Install;
            }
            if (intent == ActionKind.Check)
            {
                ShowRelease(release, state);
                return;
            }
            checking = false;
            if (state != GameState.Current)
            {
                var progress = new Progress<InstallProgress>(p => Working(p.Message,
                    p.Percent.HasValue ? T($"Version {release.Version}", $"Versión {release.Version}") : T("Your current game can stay open until you are ready.", "Puedes mantener el juego abierto hasta que termines."), p.Percent));
                await game.InstallAsync(release, progress, lifetime.Token);
            }
            if (intent == ActionKind.Play)
            {
                launching = true;
                Working(T("Starting game", "Iniciando juego"), T($"Opening {selected.Title}…", $"Abriendo {selected.Title}…"));
                var player = await Task.Run(() => game.Play(release), lifetime.Token);
                if (closing) { player.Dispose(); return; }
                ShowRelease(release, GameState.Current, player);
                return;
            }
            ShowRelease(release, GameState.Current);
        }
        catch (Exception ex) when (!closing)
        {
            Log(ex);
            if (launching)
            {
                Ready(T("Game could not start", "No se pudo iniciar el juego"), T($"Windows could not open {selected.Title}. Choose Retry to try again.", $"Windows no pudo abrir {selected.Title}. Pulsa Reintentar."), T("Retry", "Reintentar"), intent);
                return;
            }
            string message = ex switch
            {
                LowSpaceException => ex.Message,
                IOException io when (io.HResult & 0xFFFF) is 39 or 112 => T("There is not enough disk space. Free some space on the game drive and choose Retry.", "No hay suficiente espacio en disco. Libera espacio y pulsa Reintentar."),
                CryptographicException or InvalidDataException or JsonException or FormatException =>
                    T("The release could not be verified. Choose Retry to get a fresh copy.", "No se pudo verificar la versión. Pulsa Reintentar para obtener otra copia."),
                HttpRequestException or OperationCanceledException or FileNotFoundException or DirectoryNotFoundException =>
                    T("The release channel could not be reached. Check your connection and choose Retry.", "No se pudo conectar con el servidor. Revisa tu conexión y pulsa Reintentar."),
                UnauthorizedAccessException => T("Windows could not write the game files. Check folder access and choose Retry.", "Windows no pudo escribir en la carpeta del juego. Revisa los permisos y pulsa Reintentar."),
                _ => T("The operation could not finish. Close any open game, check your connection and free space, then choose Retry.", "Cierra los juegos abiertos, revisa tu conexión y el espacio disponible y pulsa Reintentar.")
            };
            Ready(checking ? T("Unable to check the required version", "No se pudo verificar la versión requerida") : T("Installation could not finish", "La instalación no pudo completarse"), message, T("Retry", "Reintentar"), intent);
        }
        catch (Exception) when (closing) { }
        finally
        {
            SetBusy(false);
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
        closing = true;
        playerWatch?.Cancel();
        if (busy) { lifetime.Cancel(); e.Cancel = true; }
        base.OnClosing(e);
    }
}
