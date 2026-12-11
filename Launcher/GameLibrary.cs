using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SidneyHarbour;

internal sealed record GameArtwork(string Title, string File)
{
    [JsonIgnore] public Uri ImageUri => new($"pack://application:,,,/{File}");
}

internal sealed record LibraryGame(string Id, string Title, string Description, string? Artwork,
    string Executable, string[] RequiredFiles, string PackagePrefix, string Manifest,
    GameArtwork[]? Gallery = null)
{
    internal const string HarbourId = "sidney-harbour";
    [JsonIgnore] public Uri? Thumbnail => Artwork == null ? null : new($"pack://application:,,,/{Artwork}");
    internal static LibraryGame[] Load()
    {
        using var catalog = typeof(LibraryGame).Assembly.GetManifestResourceStream("Monexus.Games.json")
            ?? throw new InvalidDataException("The game library is missing.");
        return Read(catalog);
    }

    internal static LibraryGame[] Read(Stream catalog)
    {
        var games = JsonSerializer.Deserialize<LibraryGame[]>(catalog);
        if (games is not { Length: > 0 }) throw new InvalidDataException("The game library is empty.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var manifests = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "launcher.json" };
        var prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            if (!Regex.IsMatch(game.Id, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z") || !ids.Add(game.Id) ||
                string.IsNullOrWhiteSpace(game.Title) || !SafePath(game.Executable) || game.Executable.Contains('/') ||
                !game.Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !Regex.IsMatch(game.Manifest, @"\A[A-Za-z0-9_-]+\.json\z") || !manifests.Add(game.Manifest) ||
                !Regex.IsMatch(game.PackagePrefix, @"\A[A-Za-z0-9][A-Za-z0-9_-]*\z") || !prefixes.Add(game.PackagePrefix) ||
                game.RequiredFiles == null || !game.RequiredFiles.All(SafePath) ||
                (game.Artwork != null && !IsArtwork(game.Artwork)) ||
                (game.Gallery != null && game.Gallery.Any(art => art == null || string.IsNullOrWhiteSpace(art.Title) || !IsArtwork(art.File))))
                throw new InvalidDataException("Invalid or duplicate game in the library.");
        }
        return games;
    }

    private static bool IsArtwork(string file) => SafePath(file) && file.StartsWith("Assets/", StringComparison.Ordinal);

    private static bool SafePath(string path) => !string.IsNullOrWhiteSpace(path) && path.Split('/').All(part =>
        part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
}
