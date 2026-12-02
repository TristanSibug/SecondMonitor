using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

static class AppUpdates
{
    const string ReleasesApi = "https://api.github.com/repos/TristanSibug/SecondMonitor/releases?per_page=20";
    const string ReleasePage = "https://github.com/TristanSibug/SecondMonitor/releases/tag/";
    static readonly HttpClient client = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    public static readonly Version InstalledVersion = typeof(AppUpdates).Assembly.GetName().Version;
    public static string VersionLabel => InstalledVersion.ToString(InstalledVersion.Revision == 0 ? 3 : 4);

    static AppUpdates()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SecondMonitor/" + VersionLabel);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static async Task<Uri> CheckAsync(CancellationToken cancellation)
    {
        using HttpResponseMessage response = await client.GetAsync(ReleasesApi, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var content = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using JsonDocument releases = await JsonDocument.ParseAsync(content, cancellationToken: cancellation).ConfigureAwait(false);
        return FindUpdate(releases.RootElement, InstalledVersion);
    }

    public static Uri FindUpdate(JsonElement releases, Version installedVersion)
    {
        if (releases.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected a list of GitHub releases.");

        Version newest = Normalize(installedVersion);
        string newestTag = null;
        foreach (JsonElement release in releases.EnumerateArray())
        {
            if (Property(release, "draft").ValueKind != JsonValueKind.False ||
                Property(release, "prerelease").ValueKind != JsonValueKind.False)
                continue;

            JsonElement tagName = Property(release, "tag_name");
            if (tagName.ValueKind != JsonValueKind.String) continue;
            string tag = tagName.GetString();
            if (!TryParseVersion(tag, out Version version) || version <= newest) continue;
            if (!HasWindowsAsset(Property(release, "assets"), version)) continue;

            newest = version;
            newestTag = tag;
        }

        return newestTag == null ? null : new Uri(ReleasePage + Uri.EscapeDataString(newestTag));
    }

    static bool HasWindowsAsset(JsonElement assets, Version releaseVersion)
    {
        if (assets.ValueKind != JsonValueKind.Array) return false;
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            JsonElement fileName = Property(asset, "name");
            if (fileName.ValueKind != JsonValueKind.String) continue;
            string name = fileName.GetString();
            if (name.Equals("SecondMonitor.exe", StringComparison.OrdinalIgnoreCase)) return true;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

            const string setupPrefix = "SecondMonitorSetup-";
            const string portablePrefix = "SecondMonitor-";
            string prefix = name.StartsWith(setupPrefix, StringComparison.OrdinalIgnoreCase) ? setupPrefix : portablePrefix;
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                TryParseVersion(name[prefix.Length..^4], out Version assetVersion) && assetVersion == releaseVersion)
                return true;
        }
        return false;
    }

    static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value)
            ? value : default;

    static bool TryParseVersion(string text, out Version version)
    {
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text[1..];
        if (!Version.TryParse(text, out version)) return false;
        version = Normalize(version);
        return true;
    }

    static Version Normalize(Version version) =>
        new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
}
