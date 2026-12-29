using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

internal static class HarbourAccount
{
    internal static readonly string SessionPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sidney Harbour", "sidney_account.json");
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(20) };

    internal static string? ApiKey()
    {
        using var stream = typeof(HarbourAccount).Assembly.GetManifestResourceStream("Monexus.Firebase.json");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        var config = JsonNode.Parse(reader.ReadToEnd());
        return string.IsNullOrEmpty((string?)config?["authEmulator"]) ? (string?)config?["apiKey"] : null;
    }

    internal static async Task SignInAsync(string email, string password, CancellationToken cancel,
        string path, HttpClient? client = null)
    {
        var key = ApiKey();
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException(T("This build has no sign-in configuration. You can still sign in inside the game.", "Esta versión no tiene acceso configurado. Puedes iniciar sesión en el juego."));
        var endpoint = "https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=" + Uri.EscapeDataString(key);
        using var response = await (client ?? Client).PostAsJsonAsync(endpoint,
            new { email = email.Trim(), password, returnSecureToken = true }, cancel);
        var result = await response.Content.ReadFromJsonAsync<JsonObject>(cancel);
        if (!response.IsSuccessStatusCode)
        {
            string? error = (string?)result?["error"]?["message"];
            throw new InvalidOperationException(error switch
            {
                "USER_DISABLED" => T("This account has been disabled.", "Esta cuenta está deshabilitada."),
                "INVALID_LOGIN_CREDENTIALS" or "INVALID_PASSWORD" or "EMAIL_NOT_FOUND" or "INVALID_EMAIL" => T("Check your email and password and try again.", "Verifica tu correo y contraseña e inténtalo de nuevo."),
                _ when error?.StartsWith("TOO_MANY_ATTEMPTS") == true => T("Too many attempts. Please try again later.", "Demasiados intentos. Inténtalo más tarde."),
                _ => T("Could not sign in. Try again later or sign in inside the game.", "Inténtalo más tarde o inicia sesión en el juego.")
            });
        }
        var token = (string?)result?["refreshToken"];
        var uid = (string?)result?["localId"];
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            throw new InvalidDataException("Incomplete sign-in response.");
        cancel.ThrowIfCancellationRequested();
        var session = Read(path);
        if ((string?)session["uid"] != uid) session = new JsonObject { ["marketing"] = (bool?)session["marketing"] ?? false };
        session["uid"] = uid;
        session["email"] = (string?)result?["email"] ?? email.Trim();
        session["remember"] = true;
        session["refreshToken"] = "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
        Write(path, session);
    }

    internal static void SignOut(string path)
    {
        var current = Read(path);
        Write(path, new JsonObject { ["remember"] = false, ["marketing"] = (bool?)current["marketing"] ?? false });
    }

    private static JsonObject Read(string path)
    {
        if (!File.Exists(path)) return new JsonObject();
        try { return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static void Write(string path, JsonObject data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, data.ToJsonString());
            File.Move(tmp, path, overwrite: true);
        }
        finally { File.Delete(tmp); }
    }
}
