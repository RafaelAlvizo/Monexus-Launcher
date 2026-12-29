using System.Windows;
using System.Windows.Controls;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal partial class BrowseGames : UserControl
{
    private sealed record Entry(LibraryGame Game, Uri? Art, string Status, bool Installed)
    {
        public string Description => Game.Id == LibraryGame.HarbourId ? T(Game.Description, "Tu pueblo junto al mar, en línea.") : Game.Description;
    }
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
                return new Entry(game, art, installed ? T("Installed", "Instalado") : T("Available to install", "Disponible para instalar"), installed);
            }
            catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or
                System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                return new Entry(game, art, T("Installation needs attention", "Revisa la instalación"), true);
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
        ResultCount.Text = shown.Length == 1 ? T("1 game", "1 juego") : T($"{shown.Length} games", $"{shown.Length} juegos");
        Empty.Visibility = shown.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCard(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Entry entry }) GameChosen?.Invoke(entry.Game);
    }
}
