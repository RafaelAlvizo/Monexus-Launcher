using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SidneyHarbour;

// The game owns sign-in. Only project the public profile fields into the launcher.
internal sealed record PlayerProfile(string Nametag, string? Motto, [property: JsonPropertyName("stats")] PlayerProfile.Stats? StatsSnapshot)
{
    internal sealed record Stats(int Day, int Friends, int Houses);
    private sealed record Account(bool Remember, PlayerProfile? Profile);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static PlayerProfile? Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024 * 1024) return null;
            var account = JsonSerializer.Deserialize<Account>(file, Options);
            if (account is not { Remember: true, Profile: { } profile } || string.IsNullOrWhiteSpace(profile.Nametag))
                return null;
            return profile;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A first run, a signed-out player or a save being written must never prevent launch.
            return null;
        }
    }
}
