using System.Windows;
using System.Windows.Controls;

namespace SidneyHarbour;

internal partial class BrowseGames : UserControl
{
    private sealed record Entry(LibraryGame Game, Uri? Art, string Status, bool Installed);
    private Entry[] entries = [];
    internal event Action<LibraryGame>? GameChosen;

    public BrowseGames() => InitializeComponent();

    internal void Refresh(Channel channel, LibraryGame[] games)
    {
        entries = games.Select(game =>
        {
            var art = game.Gallery?.LastOrDefault()?.ImageUri ?? game.Thumbnail;
            try
            {
                bool installed = new GameInstallation(channel, game).Active() != null;
                return new Entry(game, art, installed ? "Installed" : "Available to install", installed);
            }
            catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or
                System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                return new Entry(game, art, "Installation needs attention", true);
            }
        }).ToArray();
        ApplyFilter();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs args) =>
        Tag = ActualWidth < 590 ? "Compact" : null;

    private void OnFilterChanged(object sender, RoutedEventArgs args) => ApplyFilter();

    private void ApplyFilter()
    {
        var shown = InstalledOnly.IsChecked == true ? entries.Where(x => x.Installed).ToArray() : entries;
        Catalog.ItemsSource = shown;
        ResultCount.Text = shown.Length == 1 ? "1 game" : $"{shown.Length} games";
        Empty.Visibility = shown.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCard(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Entry entry }) GameChosen?.Invoke(entry.Game);
    }
}
