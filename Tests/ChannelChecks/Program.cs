using System.Net;
using System.Net.Http;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SidneyHarbour;

// Use an ephemeral TLS endpoint. Only this test client trusts the generated certificate.
using var key = RSA.Create(2048);
using var tlsKey = RSA.Create(2048);
var request = new CertificateRequest("CN=localhost", tlsKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
using var ephemeral = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
using var tls = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), null);
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0, listener => listener.UseHttps(tls)));
await using var app = builder.Build();
byte[] body = RandomNumberGenerator.GetBytes(64 * 1024);
string digest = Convert.ToHexString(SHA256.HashData(body));
var release = new GameRelease("1.2.3", "SidneyHarbour-1.2.3.zip", body.Length, body.Length, digest);
var payload = JsonSerializer.SerializeToUtf8Bytes(release);
byte[] signed = [.. Encoding.UTF8.GetBytes("game.json\n"), .. payload];
var signature = key.SignData(signed, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
byte[] envelope = JsonSerializer.SerializeToUtf8Bytes(new SignedEnvelope(Convert.ToBase64String(payload), Convert.ToBase64String(signature)));
app.MapGet("/game.json", () => Results.Bytes(envelope, "application/json"));
bool disconnect = true;
app.MapGet("/" + release.FileName, () => Results.Redirect("/assets/" + release.FileName));
app.MapGet("/assets/" + release.FileName, async (HttpContext ctx) =>
{
    ctx.Response.ContentLength = body.Length;
    if (!disconnect) { await ctx.Response.Body.WriteAsync(body); return; }
    await ctx.Response.Body.WriteAsync(body.AsMemory(0, 8192));
    await ctx.Response.Body.FlushAsync();
    await Task.Delay(100);
    ctx.Abort();
});
await app.StartAsync();
using var client = new HttpClient(new HttpClientHandler {
    ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert?.Thumbprint == tls.Thumbprint
});
string publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
using var remote = new Channel(new(app.Urls.Single(), publicKey, null), default, client);
var harbour = LibraryGame.Load().Single(g => g.Id == LibraryGame.HarbourId);
if (await remote.RequiredGameAsync(harbour) != release) throw new Exception("HTTPS manifest mismatch.");
var root = Directory.CreateTempSubdirectory("sidney-channel-check-");
try
{
    var profileFile = Path.Combine(root.FullName, "profile.json");
    if (PlayerProfile.Load(profileFile) != null) throw new Exception("Unexpected player on first launch.");
    File.WriteAllText(profileFile, """{"remember":true,"progressVersion":1,"refreshToken":"example","profile":{"nametag":"Harbour","motto":"Hello","stats":{"day":7,"friends":3,"houses":1}}}""");
    if (PlayerProfile.Load(profileFile) is not { Nametag: "Harbour", Motto: "Hello", StatsSnapshot: { Day: 7, Friends: 3, Houses: 1 } })
        throw new Exception("Could not load the remembered player.");
    File.WriteAllText(profileFile, """{"remember":false,"profile":{"nametag":"Harbour"}}""");
    if (PlayerProfile.Load(profileFile) != null) throw new Exception("Signed-out player visible.");
    File.WriteAllText(profileFile, "{");
    if (PlayerProfile.Load(profileFile) != null) throw new Exception("Partial profile should be ignored.");
    Console.WriteLine("PASS: remembered profile, guest, signed out and incomplete profile.");

    using var auth = new HttpClient(new TestSignIn());
    await HarbourAccount.SignInAsync("guest@example.org", "test-only", default, profileFile, auth);
    var saved = File.ReadAllText(profileFile);
    var encoded = JsonDocument.Parse(saved).RootElement.GetProperty("refreshToken").GetString()!;
    if (!encoded.StartsWith("dpapi:") || saved.Contains("test-only") || saved.Contains("test-token") ||
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(encoded[6..]), null, DataProtectionScope.CurrentUser)) != "test-token" ||
        PlayerProfile.Load(profileFile)?.Nametag != "guest") throw new Exception("Launcher sign-in did not create a protected session.");
    HarbourAccount.SignOut(profileFile);
    if (PlayerProfile.Load(profileFile) != null || File.ReadAllText(profileFile).Contains("dpapi:")) throw new Exception("Session survived sign-out.");
    Console.WriteLine("PASS: launcher sign-in, Windows session protection and shared sign-out.");

    var shortcut = new DesktopShortcut(root.FullName);
    shortcut.Set(true);
    if (!shortcut.IsPresent()) throw new Exception("Desktop shortcut was not created.");
    shortcut.Set(false);
    if (shortcut.IsPresent()) throw new Exception("Desktop shortcut was not removed.");
    string occupied = Path.Combine(root.FullName, "Sidney Harbour.lnk");
    using (var link = new Velopack.Windows.ShellLink { Target = Environment.SystemDirectory + @"\notepad.exe" })
        link.Save(occupied);
    var original = File.ReadAllBytes(occupied);
    shortcut.Set(false);
    try { shortcut.Set(true); throw new Exception("Shortcut name conflict was ignored."); }
    catch (IOException) { }
    if (!File.ReadAllBytes(occupied).SequenceEqual(original)) throw new Exception("Unrelated shortcut was changed.");
    Console.WriteLine("PASS: created and removed a shortcut in an isolated folder, preserving an unrelated shortcut.");

    string partial = Path.Combine(root.FullName, "package.part");
    Task Download() => remote.DownloadAsync(release.FileName, partial, release.Size, release.SHA256, _ => { }, default);
    try { await Download(); throw new Exception("Accepted a truncated response."); }
    catch (Exception ex) when (ex is IOException or HttpRequestException or CryptographicException) { }
    disconnect = false;
    await Download();
    if (!File.ReadAllBytes(partial).SequenceEqual(body)) throw new Exception("Retry did not restore the package.");
    Console.WriteLine("PASS: HTTPS signed manifest, CDN redirect, interrupted response, successful full retry.");

    string localGame = Path.Combine(root.FullName, "game");
    using var local = new Channel(new(root.FullName, publicKey, localGame), default);
    var game = new GameInstallation(local, harbour);
    if (game.StateFor(release) != GameState.NotInstalled) throw new Exception("Unexpected game on first launch.");
    if (GameInstallation.RequiredSpace(release) != release.Size + release.InstalledSize + 64L * 1024 * 1024)
        throw new Exception("Incorrect free space requirement.");
    var active = new ActiveGame("1.0.0", digest, "build-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(localGame);
    string pointer = Path.Combine(localGame, "active.json");
    File.WriteAllBytes(pointer, JsonSerializer.SerializeToUtf8Bytes(active));
    if (game.StateFor(release) != GameState.UpdateRequired) throw new Exception("Update required state missing.");
    try
    {
        await game.InstallAsync(release with { InstalledSize = long.MaxValue / 2 }, new Progress<InstallProgress>(), default);
        throw new Exception("Free-space check was skipped.");
    }
    catch (LowSpaceException) { }
    if (game.Active() != active) throw new Exception("Low disk space changed the active game.");
    Console.WriteLine("PASS: insufficient space preserves the active version.");

    var second = new LibraryGame("test-title", "Test Title", "", null, "TestGame.exe", [], "TestTitle", "test-title.json");
    using var catalog = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new[] { harbour, second }));
    var titles = LibraryGame.Read(catalog);
    if (titles.Length != 2 || local.DirectoryFor(harbour) != localGame || local.DirectoryFor(second) == localGame)
        throw new Exception("Library installation paths overlap.");
    var other = new GameInstallation(local, second);
    async Task InstallOther(string version)
    {
        string name = $"{second.PackagePrefix}-{version}.zip";
        string file = Path.Combine(root.FullName, name);
        using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
        using (var entry = archive.CreateEntry(second.Executable).Open()) entry.Write(body);
        var bytes = File.ReadAllBytes(file);
        var otherRelease = new GameRelease(version, name, bytes.Length, body.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        var json = JsonSerializer.SerializeToUtf8Bytes(otherRelease);
        byte[] signable = [.. Encoding.UTF8.GetBytes(second.Manifest + "\n"), .. json];
        var sig = key.SignData(signable, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        File.WriteAllBytes(Path.Combine(root.FullName, second.Manifest), JsonSerializer.SerializeToUtf8Bytes(
            new SignedEnvelope(Convert.ToBase64String(json), Convert.ToBase64String(sig))));
        var required = await local.RequiredGameAsync(second);
        await other.InstallAsync(required, new Progress<InstallProgress>(), default);
        if (!other.IsCurrent(required) || game.Active() != active) throw new Exception("Cross-title installation error.");
    }
    await InstallOther("1.0.0");
    await InstallOther("1.0.1");
    File.Copy(Path.Combine(root.FullName, second.Manifest), Path.Combine(root.FullName, harbour.Manifest));
    try { await local.RequiredGameAsync(harbour); throw new Exception("Accepted a different game's manifest."); }
    catch (CryptographicException) { }
    Console.WriteLine("PASS: two library entries, isolated install and update, legacy game preserved, cross-title manifest rejected.");

    if (local.Preferences != new LauncherPreferences()) throw new Exception("Unexpected preference defaults.");
    local.SavePreferences(new(Spanish: true, HideOnPlay: false, AutomaticUpdates: false));
    var beforeCopy = local.Preferences;
    var source = Path.Combine(localGame, "versions", active.Folder);
    foreach (string file in harbour.RequiredFiles.Append(harbour.Executable))
    {
        var path = Path.Combine(source, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, body);
    }
    string destination = root.CreateSubdirectory("new install").FullName;
    string unrelated = Path.Combine(destination, "important.txt");
    File.WriteAllText(unrelated, "preserve");
    try
    {
        await beforeCopy.ChangeFolderAsync(local, harbour, destination, default);
        throw new Exception("Accepted a nonempty destination.");
    }
    catch (InvalidDataException) { }
    if (File.ReadAllText(unrelated) != "preserve") throw new Exception("Modified an unrelated file.");
    File.Delete(unrelated);
    try
    {
        await beforeCopy.ChangeFolderAsync(local, harbour, destination, new CancellationToken(true));
        throw new Exception("Copy ignored cancellation.");
    }
    catch (OperationCanceledException) { }
    if (game.Active() != active || File.Exists(Path.Combine(destination, "active.json")))
        throw new Exception("Canceled copy changed the active installation.");
    local.SavePreferences(await beforeCopy.ChangeFolderAsync(local, harbour, destination, default));
    using var reopened = new Channel(local.Settings, default);
    var transferred = new GameInstallation(reopened, harbour);
    if (reopened.Preferences != (beforeCopy with { InstallFolder = destination }) ||
        !transferred.IsCurrent(release with { Version = active.Version }) ||
        reopened.DirectoryFor(second) != local.DirectoryFor(second) ||
        !File.ReadAllBytes(Path.Combine(destination, "versions", transferred.Active()!.Folder, harbour.Executable)).SequenceEqual(body) ||
        !File.Exists(Path.Combine(source, harbour.Executable)))
        throw new Exception("Could not reopen copied game and preferences.");
    local.SavePreferences(await local.Preferences.ChangeFolderAsync(local, harbour, localGame, default));
    if (game.Active() != active || local.Preferences != beforeCopy) throw new Exception("Unable to switch back.");
    File.Delete(Path.Combine(destination, ".sidney-harbour"));
    try { reopened.DirectoryFor(harbour); throw new Exception("Accepted an unmarked install folder."); }
    catch (FileNotFoundException) { }
    Console.WriteLine("PASS: preferences, folder validation, cancellation, migration, relaunch and switching back.");
}
finally
{
    root.Delete(true);
    await app.StopAsync();
}

sealed class TestSignIn : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri?.GetLeftPart(UriPartial.Path) != "https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword" ||
            request.Method != HttpMethod.Post || !(await request.Content!.ReadAsStringAsync(token)).Contains("test-only"))
            throw new Exception("Unexpected authentication request.");
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"localId":"test-user","refreshToken":"test-token","email":"guest@example.org"}""", Encoding.UTF8, "application/json")
        };
    }
}
