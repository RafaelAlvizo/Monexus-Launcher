using System.Net;
using System.Net.Http;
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
if (await remote.RequiredGameAsync() != release) throw new Exception("HTTPS manifest mismatch.");
var root = Directory.CreateTempSubdirectory("sidney-channel-check-");
try
{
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
    var game = new GameInstallation(local);
    var active = new ActiveGame("1.0.0", digest, "build-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(localGame);
    string pointer = Path.Combine(localGame, "active.json");
    File.WriteAllBytes(pointer, JsonSerializer.SerializeToUtf8Bytes(active));
    try
    {
        await game.InstallAsync(release with { InstalledSize = long.MaxValue / 2 }, new Progress<InstallProgress>(), default);
        throw new Exception("Free-space check was skipped.");
    }
    catch (LowSpaceException) { }
    if (game.Active() != active) throw new Exception("Low disk space changed the active game.");
    Console.WriteLine("PASS: insufficient space preserves the active version.");
}
finally
{
    root.Delete(true);
    await app.StopAsync();
}
