using System.Windows;
using System.Windows.Controls;
using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal partial class BooksView : UserControl
{
    private const string FirstBook = "https://mybook.to/dtt6tp";
    private sealed record Book(string Number, string Title, string Url, string? Blurb = null,
        string? Action = null, Uri? Image = null, Visibility Badge = Visibility.Collapsed);
    private Window Owner => Window.GetWindow(this);
    internal event Action<double>? Jump;

    public BooksView()
    {
        InitializeComponent();
        SpanishBooks.ItemsSource = new Book[]
        {
            new("Libro 1", "Pistas Bordadas", "https://www.amazon.com.mx/dp/B0HM7VK6Z2"),
            new("Libro 2", "Hilos de Engaño", "https://www.amazon.com.mx/dp/B0HM85QTHF"),
            new("Libro 3", "Un Patrón de Mentiras", "https://www.amazon.com.mx/dp/B0HNTJW6KV")
        };
        Refresh();
    }

    internal void Refresh()
    {
        Book Volume(int index, string title, string url, string blurb) =>
            new(T($"Book {index}", $"Libro {index}"), title, url, blurb, T($"View Book {index}", $"Ver libro {index}"),
                new Uri($"pack://application:,,,/Assets/Book{index}.png"), index >= 4 ? Visibility.Visible : Visibility.Collapsed);
        // The same Amazon routing links used by the author's bookstore.
        EnglishBooks.ItemsSource = new[]
        {
            Volume(1, "Embroidered Evidence", FirstBook,
                T("A local man’s death breaks the town’s calm.", "La muerte de un vecino rompe la calma del pueblo.")),
            Volume(2, "Threads of Deception", "https://mybook.to/33wQuE",
                T("A new loss brings Grace into a second case.", "Una nueva pérdida lleva a Grace a un segundo caso.")),
            Volume(3, "A Pattern of Lies", "https://mybook.to/DO2zIu",
                T("Old secrets in the Vancouver Island forests.", "Viejos secretos en los bosques de la isla de Vancouver.")),
            Volume(4, "Dangerous Notions", "https://mybook.to/VIWdrF",
                T("A holiday leads back to her missing husband.", "Unas vacaciones la ponen tras la pista de su marido desaparecido.")),
            Volume(5, "A Threadneedle Christmas", "https://mybook.to/uGbNPBz",
                T("Someone is hiding secrets under the lights.", "Alguien oculta secretos bajo las luces."))
        };
        ArrangePage();
    }

    private void OnJump(object sender, RoutedEventArgs args)
    {
        FrameworkElement section = sender == Esp ? Translated : sender == All ? ReadingOrder : Featured;
        Jump?.Invoke(section.TranslatePoint(new Point(), this).Y - (sender == Esp ? 0 : 24));
    }

    private void OnBook(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Book book }) OpenLink(Owner, book.Url);
    }
    private void OnAmazon(object sender, RoutedEventArgs args) => OpenLink(Owner, FirstBook);
    private void OnGetSet(object sender, RoutedEventArgs args) => OpenLink(Owner, "https://mybook.to/s5wwj");
    private void OnBuyDirect(object sender, RoutedEventArgs args) => OpenLink(Owner, "https://bookspace.com/theadueck/embroidered-evidence");
    private void OnPatterns(object sender, RoutedEventArgs args) => OpenLink(Owner, "https://www.theadueck.com/login?redirect=%2Ffree-patterns");
    private void OnAuthor(object sender, RoutedEventArgs args) => OpenLink(Owner, "https://www.theadueck.com/");

    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (args.WidthChanged) ArrangePage();
    }

    private void ArrangePage()
    {
        if (ActualWidth == 0) return;
        bool compact = ActualWidth < 740;
        Art.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Art.Width = Art.Height = ActualWidth < 1080 ? 166 : 216;
        Art.Margin = new Thickness(0, 0, ActualWidth < 1080 ? 40 : 84, 0);
        Intro.Margin = new Thickness(40, 84, compact ? 40 : ActualWidth < 1080 ? 220 : 320, compact ? 40 : 84);
        Title.FontSize = ActualWidth < 1080 ? 36 : Spanish ? 41 : 48;
        StackCards(First, Set, ActualWidth < 1160);
        StackCards(Stitch, Author, ActualWidth < 980);
        FirstCover.Width = compact ? 124 : 189;
        FirstCover.Height = compact ? 186 : 283;
        FirstCover.Margin = new Thickness(0, 0, compact ? 18 : 30, 0);
        BoxArt.Width = compact ? 124 : 169;
        EnglishBooks.Tag = ActualWidth < 700 ? 2 : ActualWidth < 1120 ? 3 : 5;
        SpanishBooks.Tag = ActualWidth < 1140 ? 1 : 3;
    }

    private static void StackCards(FrameworkElement first, FrameworkElement second, bool stack)
    {
        Grid.SetColumnSpan(first, stack ? 3 : 1);
        Grid.SetColumn(second, stack ? 0 : 2);
        Grid.SetColumnSpan(second, stack ? 3 : 1);
        Grid.SetRow(second, stack ? 1 : 0);
        second.Margin = new Thickness(0, stack ? 24 : 0, 0, 0);
    }
}
