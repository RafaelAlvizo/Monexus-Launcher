using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SidneyHarbour;

// The profile badge never needs to decrypt the session.
internal sealed record PlayerProfile(string Nametag, string? Motto, [property: JsonPropertyName("stats")] PlayerProfile.Stats? StatsSnapshot)
{
    internal sealed record Stats(int Day, int Friends, int Houses);
    private sealed record Account(bool Remember, string? Email, string? RefreshToken, int ProgressVersion, PlayerProfile? Profile);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static PlayerProfile? Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024 * 1024) return null;
            var account = JsonSerializer.Deserialize<Account>(file, Options);
            if (account is not { Remember: true } || string.IsNullOrEmpty(account.RefreshToken)) return null;
            // The game fetches the nametag from the verified account on first launch.
            if (account.Profile is not { } profile || string.IsNullOrWhiteSpace(profile.Nametag))
                return new PlayerProfile(account.Email?.Split('@')[0] ?? "Signed in", null, null);
            return account.ProgressVersion >= 1 ? profile : profile with { StatsSnapshot = null };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A first run, a signed-out player or a save being written must never prevent launch.
            return null;
        }
    }
}
