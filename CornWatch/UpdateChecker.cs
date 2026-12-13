using System.Net.Http;
using System.Text.Json;

namespace CornWatch;

internal sealed class UpdateInfo
{
    public bool IsNewer { get; init; }
    public string? LatestTag { get; init; }
    public string? ReleaseUrl { get; init; }
}

// Non-blocking check against GitHub Releases.
// Never throws; returns null when the check couldn't complete
// (offline, rate-limited, API shape changed).
internal static class UpdateChecker
{
    private static readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
        DefaultRequestHeaders = { { "User-Agent", AppInfo.UserAgent }, { "Accept", "application/vnd.github+json" } },
    };

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync(
                $"https://api.github.com/repos/{AppInfo.RepoOwner}/{AppInfo.RepoName}/releases/latest", ct);
            if (!resp.IsSuccessStatusCode)
            {
                SessionLog.Write($"[UPDATE] GitHub returned {(int)resp.StatusCode}");
                return null;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            string? Get(string prop) =>
                doc.RootElement.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            var tag = Get("tag_name");
            if (string.IsNullOrWhiteSpace(tag)) return null;

            var newer = IsNewer(tag, AppInfo.Version);
            SessionLog.Write($"[UPDATE] latest={tag} current={AppInfo.Version} newer={newer}");
            return new UpdateInfo { IsNewer = newer, LatestTag = tag, ReleaseUrl = Get("html_url") ?? AppInfo.ReleasesUrl };
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex)
        {
            SessionLog.Write("UPDATE", ex);
            return null;
        }
    }

    // Numeric comparison of the x.y.z core; on a tie, a release beats its own pre-releases
    // (1.0.0 is newer than 1.0.0-rc.1) and pre-releases compare as SemVer does (rc.2 > rc.1).
    // "+build" metadata is ignored.
    internal static bool IsNewer(string remoteTag, string local)
    {
        var (remoteCore, remotePre) = Split(remoteTag);
        var (localCore, localPre) = Split(local);
        if (!Version.TryParse(remoteCore, out var remote) || !Version.TryParse(localCore, out var current)) return false;
        if (remote != current) return remote > current;
        if (remotePre is null) return localPre is not null;
        return localPre is not null && ComparePreRelease(remotePre, localPre) > 0;
    }

    private static (string core, string? preRelease) Split(string v)
    {
        if (string.IsNullOrWhiteSpace(v)) return ("0.0.0", null);
        v = v.Trim();
        if (v.StartsWith('v') || v.StartsWith('V')) v = v[1..];
        var plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        var space = v.IndexOf(' ');
        if (space >= 0) v = v[..space];
        string? pre = null;
        var dash = v.IndexOf('-');
        if (dash > 0)
        {
            pre = v[(dash + 1)..];
            v = v[..dash];
            if (pre.Length == 0) pre = null;
        }
        return (v.Contains('.') ? v : v + ".0", pre);
    }

    // SemVer 2.0 rule 11: dot-separated identifiers, numeric ones compared as numbers and
    // ranked below text ones; a longer list wins when all shared identifiers are equal.
    private static int ComparePreRelease(string a, string b)
    {
        var x = a.Split('.');
        var y = b.Split('.');
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            var xNum = long.TryParse(x[i], out var xn);
            var yNum = long.TryParse(y[i], out var yn);
            var cmp = xNum && yNum ? xn.CompareTo(yn)
                    : xNum ? -1
                    : yNum ? 1
                    : string.CompareOrdinal(x[i], y[i]);
            if (cmp != 0) return cmp;
        }
        return x.Length.CompareTo(y.Length);
    }
}
