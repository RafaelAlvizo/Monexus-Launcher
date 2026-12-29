using System.IO;
using System.Text.Json;

namespace SidneyHarbour;

// The lock and preferences stay in the original per-user directory even when the game moves.
internal sealed record LauncherPreferences(bool Spanish = false, bool HideOnPlay = true,
    bool AutomaticUpdates = true, string? InstallFolder = null)
{
    private const string FileName = "launcher-settings.json";
    private const string Marker = ".sidney-harbour";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal static LauncherPreferences Load(string root)
    {
        try
        {
            var file = Path.Combine(root, FileName);
            return File.Exists(file) ? JsonSerializer.Deserialize<LauncherPreferences>(File.ReadAllBytes(file)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    internal void Save(string root)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, FileName);
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal string GameRoot(string root)
    {
        if (InstallFolder == null) return root;
        var directory = ValidateFolder(InstallFolder);
        // Never run the installer's staging cleanup in an unrelated folder or on a replacement drive.
        if (!Paths.Equals(File.ReadAllText(Path.Combine(directory, Marker)), root))
            throw new InvalidDataException("This folder belongs to a different installation.");
        return directory;
    }

    private static string ValidateFolder(string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || Path.GetPathRoot(folder)?.Length != 3)
            throw new InvalidDataException("Select a local game folder.");
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (path.Length <= 3 || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Select a dedicated game folder.");
        return path;
    }

    internal async Task<LauncherPreferences> ChangeFolderAsync(Channel channel, LibraryGame game, string folder,
        CancellationToken token)
    {
        string destination = ValidateFolder(folder);
        string root = channel.GameDirectory;
        string? target = Paths.Equals(destination, root) ? null : destination;
        if (Paths.Equals(InstallFolder, target)) return this;
        string previous = InstallFolder ?? root;
        if (destination.StartsWith(previous + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a folder outside the installed game.");
        var next = this with { InstallFolder = target };
        if (target != null)
        {
            if (Directory.EnumerateFileSystemEntries(target).Any())
            {
                if (!File.Exists(Path.Combine(target, Marker))) throw new InvalidDataException("Select an empty folder.");
                next.GameRoot(root);
            }
            else
            {
                using var marker = new StreamWriter(new FileStream(Path.Combine(target, Marker), FileMode.CreateNew));
                marker.Write(root);
            }
        }

        // A previously selected installation will be checked against the signed channel before play.
        if (File.Exists(Path.Combine(destination, "active.json"))) return next;
        if (InstallFolder != null && !Directory.Exists(InstallFolder)) return next;
        var active = new GameInstallation(channel, game).Active();
        if (active == null) return next;
        var source = Path.Combine(GameRoot(root), "versions", active.Folder);
        await Task.Run(() =>
        {
            string slot = "build-" + Guid.NewGuid().ToString("N");
            string copy = Path.Combine(destination, "versions", slot);
            Directory.CreateDirectory(copy);
            string temporary = Path.Combine(copy, "active.new");
            try
            {
                CopyBuild(source, copy, token);
                token.ThrowIfCancellationRequested();
                File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(active with { Folder = slot }));
                File.Move(temporary, Path.Combine(destination, "active.json"));
            }
            catch
            {
                try { Directory.Delete(copy, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
        }, token);
        return next;
    }

    private static void CopyBuild(string from, string to, CancellationToken token)
    {
        if (File.GetAttributes(from).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        foreach (var entry in new DirectoryInfo(from).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            var target = Path.Combine(to, entry.Name);
            if (entry is DirectoryInfo)
            {
                Directory.CreateDirectory(target);
                CopyBuild(entry.FullName, target, token);
            }
            else File.Copy(entry.FullName, target);
        }
    }
}
