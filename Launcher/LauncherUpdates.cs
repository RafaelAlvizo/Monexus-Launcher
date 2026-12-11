using System.IO;
using Velopack;
using Velopack.Exceptions;

namespace SidneyHarbour;

internal sealed class LauncherUpdates(Channel channel) : UpdateManager(channel)
{
    internal async Task FetchAsync(UpdateInfo update, Action<int> progress, CancellationToken token)
    {
        // DownloadUpdatesAsync verifies new packages, but skips a file already present in its cache.
        var release = update.TargetFullRelease;
        await DownloadUpdatesAsync(update, progress, token);
        try { await VerifyPackageChecksumAsync(release); }
        catch (ChecksumFailedException ex)
        {
            File.Delete(ex.FilePath);
            throw;
        }
    }
}
