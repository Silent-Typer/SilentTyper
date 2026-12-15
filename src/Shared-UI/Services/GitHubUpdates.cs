using System.Net;
using System.Text.RegularExpressions;

namespace SilentTyper.App.Services;

internal sealed record PublishedBuild(Version Version, Uri Download, string Hash = "", long Size = 0);

internal static partial class GitHubUpdates
{
    // Keep the legacy fallback independent of the current source-only README.
    internal const string Root = "https://raw.githubusercontent.com/Silent-Typer/SilentTyper/v3.2.3/";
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

    internal static async Task<PublishedBuild> ReadLegacyAsync(HttpClient client, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Root + "README.md");
        request.Headers.UserAgent.ParseAdd("SilentTyper");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        return Parse(text, Platform);
    }
}
