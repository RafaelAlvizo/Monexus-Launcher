using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Velopack;

namespace SidneyHarbour;

public partial class LauncherWindow : Window
{
    private enum ActionKind { Check, Install, Update, Play }
    private readonly Channel channel;
    private readonly CancellationTokenSource lifetime;
    private readonly LauncherUpdates updater;
    private readonly LibraryGame[] games;
    private LibraryGame lastGame;
    private ActionKind selectionIntent;
    private ActionKind next;
    private bool busy;
    private bool closing;
    private bool readingShortcut;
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
        if (updater.IsInstalled)
        {
            ShortcutOption.Visibility = Visibility.Visible;
            ReadShortcut();
        }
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
        var window = new UpdatesWindow(this, channel.Settings, games);
        if (window.ShowDialog() != true) return;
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

    private async void OnGameSelected(object sender, SelectionChangedEventArgs args)
    {
        if (GameList.SelectedItem is not LibraryGame selected) return;
        lastGame = selected;
        var intent = selectionIntent;
        selectionIntent = ActionKind.Check;
        BrowsePage.Visibility = Visibility.Collapsed;
        DetailPage.Visibility = Visibility.Visible;
        DetailPage.ScrollToTop();
        GameTitle.Text = selected.Title;
        Tagline.Text = selected.Description;
        ArtworkList.ItemsSource = selected.Gallery;
        GalleryPanel.Visibility = selected.Gallery is { Length: > 1 } ? Visibility.Visible : Visibility.Collapsed;
        if (selected.Gallery is { Length: > 0 }) ArtworkList.SelectedIndex = 0;
        else ShowCover(selected.Thumbnail);
        if (IsLoaded) Reveal(HeroCopy);
        if (IsLoaded) await RunAsync(intent);
    }

    private void OnArtworkSelected(object sender, SelectionChangedEventArgs args)
    {
        if (ArtworkList.SelectedItem is GameArtwork artwork) ShowCover(artwork.ImageUri);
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
                { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Bottom };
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

    private void OnActionHover(object sender, MouseEventArgs args)
    {
        var offset = (TranslateTransform)Primary.RenderTransform;
        double from = offset.Y;
        double to = Primary.IsMouseOver && MotionEnabled ? -2 : 0;
        offset.Y = to;
        offset.BeginAnimation(TranslateTransform.YProperty, MotionEnabled ? Transition(from, to, 120) : null);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (RailColumn == null) return;
        RailColumn.Width = new GridLength(ActualWidth < 840 ? 181 : 224);
        Wordmark.FontSize = ActualWidth < 840 ? 20 : 25;
        ArrangePage();
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs args) => ArrangePage();

    private void ArrangePage()
    {
        if (PageBody == null || Primary == null || PageBody.ActualWidth <= 0) return;
        bool narrow = PageBody.ActualWidth < 530;
        Hero.Height = Math.Clamp(Math.Min(PageBody.ActualWidth * 0.56, ActualHeight * 0.46), 205, 440);
        GameTitle.FontSize = narrow ? 37 : 53;
        Grid.SetColumnSpan(StatusBlock, narrow ? 2 : 1);
        Grid.SetRow(Primary, narrow ? 1 : 0);
        Grid.SetColumn(Primary, narrow ? 0 : 1);
        Primary.Margin = narrow ? new Thickness(0,12,0,0) : new Thickness(18,0,0,0);
        Primary.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    protected override void OnSourceInitialized(EventArgs args)
    {
        base.OnSourceInitialized(args);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int enabled = 1, rounded = 2, plum = 0x003D2F42;
            DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(hwnd, 33, ref rounded, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE
            DwmSetWindowAttribute(hwnd, 35, ref plum, sizeof(int)); // DWMWA_CAPTION_COLOR in BGR
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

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
        StatusGlyph.Text = "\uE895";
        Details.Text = percent.HasValue ? $"{message}   {percent}%" : message;
        Primary.Visibility = Visibility.Collapsed;
        Meter.Visibility = Visibility.Visible;
        Meter.IsIndeterminate = percent == null;
        Meter.Value = percent ?? 0;
    }

    private void Ready(string title, string message, string label, ActionKind action)
    {
        next = action;
        bool retry = label == "Retry";
        StatusGlyph.Text = retry ? "\uE7BA" : action == ActionKind.Play ? "\uE73E" : "\uE896";
        Primary.Tag = retry ? "\uE72C" : action == ActionKind.Play ? "\uE768" : "\uE896";
        StatusTitle.Text = title;
        Details.Text = message;
        Meter.Visibility = Visibility.Collapsed;
        Primary.Content = label;
        Primary.Visibility = Visibility.Visible;
        Reveal(ActionCard);
        if (!GameList.IsKeyboardFocusWithin) Primary.Focus();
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

    private async Task RunAsync(ActionKind intent)
    {
        if (busy || GameList.SelectedItem is not LibraryGame selected) return;
        busy = true;
        GameList.IsEnabled = BrowseNav.IsEnabled = UpdatesNav.IsEnabled = false;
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
                    ActionKind.Play or ActionKind.Update => ["--resume-play", selected.Id],
                    ActionKind.Install => ["--resume-install", selected.Id],
                    _ => ["--resume-check", selected.Id]
                };
                updater.ApplyUpdatesAndRestart(update, resume);
                return;
            }
            var release = await channel.RequiredGameAsync(selected);
            bool current = game.IsCurrent(release);
            bool firstInstall = game.Active() == null;
            if (!current && intent == ActionKind.Check)
            {
                if (firstInstall)
                    Ready($"Install {selected.Title}", $"Download the game to this computer ({release.Size / 1048576d:N0} MB).", "Install Game", ActionKind.Install);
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
            GameList.IsEnabled = BrowseNav.IsEnabled = UpdatesNav.IsEnabled = true;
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
