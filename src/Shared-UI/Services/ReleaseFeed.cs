using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SilentTyper.App.Services;

internal static partial class GitHubUpdates
{
    internal const string Latest = "https://api.github.com/repos/Silent-Typer/SilentTyper/releases/latest";
    internal const string Releases = "https://github.com/Silent-Typer/SilentTyper/releases/download/";
    internal const int Limit = 160 * 1024 * 1024;

    internal static PublishedBuild ReadRelease(string json, string platform)
    {
        using var data = JsonDocument.Parse(json);
        var root = data.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
            !Regex.IsMatch(tag, @"\Av\d{1,5}\.\d{1,5}\.\d{1,5}\z") ||
            !Version.TryParse(tag[1..], out var version) || $"v{version}" != tag)
            throw new InvalidDataException();
        var name = $"SilentTyper-{version}-{platform}.tar.gz";
        var asset = root.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        var digest = asset.GetProperty("digest").GetString() ?? "";
        var size = asset.GetProperty("size").GetInt64();
        if (!Regex.IsMatch(digest, @"\Asha256:[a-f0-9]{64}\z") || size is <= 0 or > Limit)
            throw new InvalidDataException();
        return new(version, new Uri($"{Releases}{tag}/{name}"), digest[7..], size);
    }

    internal static async Task<PublishedBuild> FetchAsync(HttpClient client, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
        request.Headers.UserAgent.ParseAdd("SilentTyper");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        // Until the first stable Release exists, only report the old build's version.
        // README links are never installation sources.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var legacy = await ReadLegacyAsync(client, token).ConfigureAwait(false);
            if (legacy.Version > Installed) throw new InvalidDataException();
            return legacy;
        }
        response.EnsureSuccessStatusCode();
        try { return ReadRelease(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false), Platform); }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("Unrecognized release.", ex);
        }
    }
}
