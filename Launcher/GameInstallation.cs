using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal sealed record ActiveGame(string Version, string SHA256, string Folder);
internal sealed record InstallProgress(string Message, int? Percent = null);
internal enum GameState { NotInstalled, UpdateRequired, Current }

internal sealed class GameInstallation(Channel channel, LibraryGame game)
{
    private string Root => channel.DirectoryFor(game);
    private string Versions => Path.Combine(Root, "versions");
    private string Pointer => Path.Combine(Root, "active.json");
    private string Player => game.Executable;
    internal ActiveGame? Active()
    {
        if (!File.Exists(Pointer)) return null;
        var active = JsonSerializer.Deserialize<ActiveGame>(File.ReadAllBytes(Pointer)) ?? throw new InvalidDataException();
        if (!Version.TryParse(active.Version, out _) || !Channel.IsDigest(active.SHA256) || !IsSlot(active.Folder))
            throw new InvalidDataException("Invalid local installation record.");
        return active;
    }

    private static bool IsSlot(string name) => Regex.IsMatch(name, @"\Abuild-[a-f0-9]{32}\z");
    private bool Complete(string folder) => File.Exists(Path.Combine(folder, Player)) &&
        game.RequiredFiles.All(name => File.Exists(Path.Combine(folder, name)));

    internal bool IsCurrent(GameRelease required) => StateFor(required) == GameState.Current;

    internal GameState StateFor(GameRelease required)
    {
        var active = Active();
        if (active == null) return GameState.NotInstalled;
        int comparison = Version.Parse(active.Version).CompareTo(Version.Parse(required.Version));
        if (comparison > 0 || (comparison == 0 && !required.SHA256.Equals(active.SHA256, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The channel returned an older or conflicting release.");
        return comparison == 0 && Complete(Path.Combine(Versions, active.Folder))
            ? GameState.Current : GameState.UpdateRequired;
    }

    internal static long RequiredSpace(GameRelease release) =>
        checked(release.Size + release.InstalledSize + 64L * 1024 * 1024);

    internal async Task InstallAsync(GameRelease release, IProgress<InstallProgress> progress, CancellationToken token)
    {
        Directory.CreateDirectory(Versions);
        CleanUnused(Active()?.Folder);
        string staging = Path.Combine(Root, "staging");
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        string unpacked = Path.Combine(staging, "player");
        Directory.CreateDirectory(unpacked);
        try
        {
            long needed = RequiredSpace(release);
            if (new DriveInfo(Path.GetPathRoot(Root)!).AvailableFreeSpace < needed)
                throw new LowSpaceException(T($"You need {Math.Ceiling(needed / 1073741824d):0} GB free on {Path.GetPathRoot(Root)}. Free some space, then choose Retry.", $"Necesitas {Math.Ceiling(needed / 1073741824d):0} GB libres en {Path.GetPathRoot(Root)}. Libera espacio y pulsa Reintentar."));
            string package = Path.Combine(staging, "download.zip");
            await channel.DownloadAsync(release.FileName, package, release.Size, release.SHA256,
                n => progress.Report(new(T("Downloading game", "Descargando juego"), n)), token);
            progress.Report(new(T("Installing game", "Instalando juego"), 0));
            await Task.Run(() => Extract(package, unpacked, release, progress, token), token);
            if (!Complete(unpacked)) throw new InvalidDataException("Unity player files are missing.");
            await WaitForPlayerAsync(progress, token);
            // The channel may change while the game closes or a large download is in flight.
            if (await channel.RequiredGameAsync(game) != release)
                throw new InvalidDataException("A newer release is available. Try again.");
            token.ThrowIfCancellationRequested();
            string slot = "build-" + Guid.NewGuid().ToString("N");
            var active = new ActiveGame(release.Version, release.SHA256, slot);
            string next = Path.Combine(staging, "active.new");
            using (var output = File.Create(next))
            {
                JsonSerializer.Serialize(output, active);
                output.Flush(true);
            }
            Directory.Move(unpacked, Path.Combine(Versions, slot));
            File.Move(next, Pointer, true);
            CleanUnused(slot);
        }
        finally { TryDelete(staging); }
    }

    private void CleanUnused(string? activeFolder)
    {
        // Recover a slot left by a crash between the directory rename and the pointer swap.
        foreach (var player in Players()) { player.Dispose(); return; }
        try
        {
            foreach (string path in Directory.EnumerateDirectories(Versions, "build-*"))
                if (IsSlot(Path.GetFileName(path)) && Path.GetFileName(path) != activeFolder) TryDelete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDelete(string folder)
    {
        try { Directory.Delete(folder, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void Extract(string package, string output, GameRelease release, IProgress<InstallProgress> progress, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(package);
        if (zip.Entries.Sum(e => e.Length) != release.InstalledSize) throw new InvalidDataException("Invalid expanded size.");
        long written = 0;
        int last = -1;
        var buffer = new byte[262144];
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string normalized = entry.FullName.Replace('\\', '/');
            bool directory = normalized.EndsWith('/');
            string[] parts = normalized.TrimEnd('/').Split('/');
            if (parts.Any(p => p.Length == 0 || p.EndsWith('.') || p.EndsWith(' ') || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(p, @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase)))
                throw new InvalidDataException("Invalid archive path.");
            string target = Path.Combine(output, Path.Combine(parts));
            if (directory) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = entry.Open();
            using var dest = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int count;
            long entrySize = 0;
            while ((count = source.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                entrySize += count;
                if (entrySize > entry.Length) throw new InvalidDataException("Invalid file length.");
                dest.Write(buffer, 0, count);
                written += count;
                int percent = (int)(100d * written / release.InstalledSize);
                if (last != percent) { last = percent; progress.Report(new(T("Installing game", "Instalando juego"), percent)); }
            }
            if (entrySize != entry.Length) throw new InvalidDataException("Incomplete archive.");
        }
    }

    private IEnumerable<Process> Players()
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Player)))
        {
            bool ours;
            try { ours = process.MainModule?.FileName.StartsWith(Versions + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true; }
            catch (InvalidOperationException) { ours = false; }
            catch (Win32Exception) { ours = !process.HasExited; }
            if (ours) yield return process; else process.Dispose();
        }
    }

    private async Task WaitForPlayerAsync(IProgress<InstallProgress> progress, CancellationToken token)
    {
        foreach (var process in Players())
            using (process)
            {
                progress.Report(new(T($"Close {game.Title} to finish the update.", $"Cierra {game.Title} para completar la actualización.")));
                await process.WaitForExitAsync(token);
            }
    }

    internal Process? RunningPlayer() => Players().FirstOrDefault();

    // The caller owns the process handle, including when the game was already open.
    internal Process Play(GameRelease required)
    {
        if (!IsCurrent(required)) throw new InvalidDataException("The required build is missing.");
        if (RunningPlayer() is { } existing) return existing;
        string directory = Path.Combine(Versions, Active()!.Folder);
        return Process.Start(new ProcessStartInfo(Path.Combine(directory, Player))
            { WorkingDirectory = directory, UseShellExecute = false })
            ?? throw new IOException("Windows could not start the game.");
    }
}

internal sealed class LowSpaceException(string message) : IOException(message);
