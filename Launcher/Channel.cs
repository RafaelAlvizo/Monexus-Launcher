using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace SidneyHarbour;

internal sealed record ChannelSettings(string Location, string PublicKey, string? LocalGameDirectory);
internal sealed record SignedEnvelope(string Payload, string Signature);
internal sealed record GameRelease(string Version, string FileName, long Size, long InstalledSize, string SHA256)
{
    internal void Validate(LibraryGame game)
    {
        if (!System.Version.TryParse(Version, out var version) || version.Build < 0 || version.Revision >= 0 ||
            version.ToString() != Version || FileName != $"{game.PackagePrefix}-{Version}.zip" ||
            Size <= 0 || InstalledSize <= 0 || !Channel.IsDigest(SHA256))
            throw new InvalidDataException("Invalid game manifest.");
    }
}

internal sealed class Channel : IUpdateSource, IDisposable
{
    // Release assets are served by an HTTPS CDN. .NET refuses HTTPS-to-HTTP redirects.
    private static readonly HttpClient Http = new(new HttpClientHandler { MaxAutomaticRedirections = 5, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(30) };
    private readonly RSA key = RSA.Create();
    private readonly HttpClient client;
    private readonly Uri? address;
    private readonly string? folder;
    private readonly CancellationToken closing;
    internal string GameDirectory { get; }
    internal ChannelSettings Settings { get; }
    internal LauncherPreferences Preferences { get; private set; }

    internal Channel(ChannelSettings settings, CancellationToken closing, HttpClient? client = null)
    {
        Settings = settings;
        this.closing = closing;
        this.client = client ?? Http;
        if (Path.IsPathFullyQualified(settings.Location) && Path.GetPathRoot(settings.Location)?.Length == 3)
            folder = Path.GetFullPath(settings.Location);
        else if (Uri.TryCreate(settings.Location.TrimEnd('/') + "/", UriKind.Absolute, out var url) &&
                 url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length + url.Query.Length + url.Fragment.Length == 0)
            address = url;
        else throw new InvalidDataException("Invalid release channel.");
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(settings.PublicKey), out _);
        GameDirectory = folder != null && !string.IsNullOrWhiteSpace(settings.LocalGameDirectory)
            ? Path.GetFullPath(settings.LocalGameDirectory)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Monexus", "Sidney Harbour Game");
        Preferences = LauncherPreferences.Load(GameDirectory);
    }

    internal static bool IsDigest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal void SavePreferences(LauncherPreferences preferences)
    {
        preferences.Save(GameDirectory);
        Preferences = preferences;
    }

    internal string DirectoryFor(LibraryGame game) => game.Id == LibraryGame.HarbourId ? Preferences.GameRoot(GameDirectory)
        : folder != null ? Path.Combine(GameDirectory, "library", game.Id)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Monexus", "Games", game.Id);

    // Only release basenames cross the channel boundary. A response owns its stream for the entire copy.
    private async Task ReadAsync(string name, Func<Stream, Task> consume, CancellationToken token)
    {
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z"))
            throw new InvalidDataException("Invalid package name.");
        if (folder != null)
        {
            using var file = File.OpenRead(Path.Combine(folder, name));
            await consume(file).ConfigureAwait(false);
            return;
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address!, name));
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await consume(stream).ConfigureAwait(false);
    }

    // An idle timeout also covers the body after the HTTP headers arrive.
    private static async Task<int> ReadChunk(Stream input, Memory<byte> buffer, CancellationToken token)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        idle.CancelAfter(TimeSpan.FromSeconds(40));
        return await input.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
    }

    private async Task<byte[]> ReadSignedAsync(string name)
    {
        using var bytes = new MemoryStream();
        await ReadAsync(name, async stream =>
        {
            var buffer = new byte[16384];
            int count;
            while ((count = await ReadChunk(stream, buffer, closing).ConfigureAwait(false)) != 0)
            {
                if (bytes.Length + count > 2 * 1024 * 1024) throw new InvalidDataException("Release feed is too large.");
                bytes.Write(buffer, 0, count);
            }
        }, closing).ConfigureAwait(false);
        var envelope = JsonSerializer.Deserialize<SignedEnvelope>(bytes.ToArray()) ?? throw new InvalidDataException();
        var payload = Convert.FromBase64String(envelope.Payload);
        byte[] signed = [.. Encoding.UTF8.GetBytes(name + "\n"), .. payload];
        if (!key.VerifyData(signed, Convert.FromBase64String(envelope.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new CryptographicException("Invalid publisher signature.");
        return payload;
    }

    internal async Task<GameRelease> RequiredGameAsync(LibraryGame game)
    {
        var release = JsonSerializer.Deserialize<GameRelease>(await ReadSignedAsync(game.Manifest).ConfigureAwait(false))
            ?? throw new InvalidDataException("Empty game manifest.");
        release.Validate(game);
        return release;
    }

    internal async Task DownloadAsync(string name, string output, long size, string? digest, Action<int> progress, CancellationToken token)
    {
        if (size <= 0 || (digest != null && !IsDigest(digest))) throw new InvalidDataException("Invalid package metadata.");
        using var hash = digest != null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        using var file = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None, 131072, true);
        long written = 0;
        int last = -1;
        await ReadAsync(name, async input =>
        {
            var buffer = new byte[131072];
            int count;
            while ((count = await ReadChunk(input, buffer, token).ConfigureAwait(false)) > 0)
            {
                written = checked(written + count);
                if (written > size) throw new InvalidDataException("Unexpected package length.");
                hash?.AppendData(buffer, 0, count);
                await file.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                int percent = (int)(100d * written / size);
                if (percent != last) { last = percent; progress(percent); }
            }
        }, token).ConfigureAwait(false);
        if (written != size || (hash != null && !Convert.ToHexString(hash.GetHashAndReset()).Equals(digest, StringComparison.OrdinalIgnoreCase)))
            throw new CryptographicException("The package did not match the signed manifest.");
        file.Flush(true);
    }

    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel,
        Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        var feed = VelopackAssetFeed.FromJson(Encoding.UTF8.GetString(await ReadSignedAsync("launcher.json").ConfigureAwait(false)));
        if (feed.Assets is not { Length: > 0 } || feed.Assets.Any(a => a.PackageId != appId || !IsDigest(a.SHA256) ||
            a.Size <= 0 || a.Type != VelopackAssetType.Full || !Regex.IsMatch(a.FileName, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\.nupkg\z")))
            throw new InvalidDataException("Invalid launcher feed.");
        return feed;
    }

    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken)
        => DownloadAsync(releaseEntry.FileName, localFile, releaseEntry.Size, null, progress, cancelToken);

    public void Dispose() => key.Dispose();
}
