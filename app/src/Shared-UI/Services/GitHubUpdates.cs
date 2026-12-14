using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SilentTyper.App.Services;

internal sealed record PublishedBuild(Version Version, Uri Download);

internal static class GitHubUpdates
{
    internal const string Root = "https://raw.githubusercontent.com/Silent-Typer/SilentTyper/main/";
    internal const string Latest = "https://api.github.com/repos/Silent-Typer/SilentTyper/releases/latest";
    internal const string ReleaseRoot = "https://github.com/Silent-Typer/SilentTyper/releases/download/";
    internal static readonly Version Installed = Version.Parse(typeof(GitHubUpdates).Assembly.GetName().Version!.ToString(3));
    internal static readonly string Platform = OperatingSystem.IsMacOS() ? "osx-arm64" : "win-x64";

    // Only accept the repository's relative, versioned ZIP links. A README
    // change cannot direct users to an arbitrary host or launch a command.
    private static readonly Regex Links = new(
        @"\]\(\s*(?:\./)?(?<version>[0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8})/Downloads/SilentTyper-\k<version>-(?<platform>osx-arm64|win-x64)\.zip\s*\)",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    internal static PublishedBuild Parse(string markdown, string platform)
    {
        Version? latest = null;
        foreach (Match link in Links.Matches(markdown))
        {
            var value = link.Groups["version"].Value;
            if (link.Groups["platform"].Value == platform && Version.TryParse(value, out var version) &&
                version.ToString() == value && (latest == null || version > latest))
                latest = version;
        }
        if (latest == null) throw new InvalidDataException("No matching stable build.");
        return new(latest, new Uri($"{Root}{latest}/Downloads/SilentTyper-{latest}-{platform}.zip"));
    }

    internal static HttpClient CreateClient() => new(new HttpClientHandler
    {
        UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All
    })
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 128 * 1024
    };

    internal static PublishedBuild ParseRelease(string json, string platform)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            tag is null || !Regex.IsMatch(tag, @"\Av[0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8}\z", RegexOptions.CultureInvariant) ||
            !Version.TryParse(tag[1..], out var version) || version.ToString(3) != tag[1..] ||
            platform is not ("osx-arm64" or "win-x64"))
            throw new InvalidDataException("No matching stable build.");

        var name = $"SilentTyper-{platform}.zip";
        var expected = $"{ReleaseRoot}{tag}/{name}";
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
            if (asset.GetProperty("name").GetString() == name &&
                asset.GetProperty("state").GetString() == "uploaded" &&
                asset.GetProperty("size").GetInt64() > 0 &&
                asset.GetProperty("browser_download_url").GetString() == expected)
                return new(version, new Uri(expected));
        throw new InvalidDataException("No matching release asset.");
    }

    internal static async Task<PublishedBuild> FetchAsync(HttpClient client, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
        request.Headers.UserAgent.ParseAdd("SilentTyper");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
            return ParseRelease(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false), Platform);
        }

        // Existing installations may still be running before the first tagged release.
        using var legacy = new HttpRequestMessage(HttpMethod.Get, Root + "README.md");
        legacy.Headers.UserAgent.ParseAdd("SilentTyper");
        legacy.Headers.CacheControl = new() { NoCache = true };
        using var legacyResponse = await client.SendAsync(legacy, token).ConfigureAwait(false);
        legacyResponse.EnsureSuccessStatusCode();
        return Parse(await legacyResponse.Content.ReadAsStringAsync(token).ConfigureAwait(false), Platform);
    }
}
