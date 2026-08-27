using System.Net.Http;
using System.Text.Json;

namespace ZaparoBar.Updates;

/// <summary>
/// Asks GitHub whether a newer release exists. One anonymous GET of a public endpoint, on a
/// timer measured in days, and nothing about this machine goes with it — no identifier, no
/// telemetry, no crash report. It can be turned off, and when it is, nothing is sent at all.
/// </summary>
internal static class UpdateCheck
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/lazcoder/zaparo-bar/releases/latest";

    /// <summary>
    /// The newest published version, or null if the question could not be answered — no network,
    /// a rate limit, a repository with no releases yet. None of those are worth telling anyone
    /// about: a failed update check is not a problem the person at the keyboard can fix.
    /// </summary>
    public static async Task<Version?> LatestAsync(CancellationToken cancellation = default)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

            // GitHub rejects requests without one, and naming the app is the honest answer.
            client.DefaultRequestHeaders.Add("User-Agent", "ZaparoBar");
            client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");

            string json = await client.GetStringAsync(LatestReleaseUrl, cancellation);

            using JsonDocument document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("tag_name", out JsonElement tag)) return null;

            string? name = tag.GetString()?.TrimStart('v', 'V');
            return Version.TryParse(name, out Version? parsed) ? parsed : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>This build's own version, for comparing against what was found.</summary>
    public static Version Current =>
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);
}
