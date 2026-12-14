using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.App.Services;

namespace SilentTyper.Platform.Windows.Tests;

#if LIVE_UPDATE_TEST
[TestClass]
public sealed class LiveUpdates
{
    [TestMethod]
    public async Task PublicGitHubDownloadExists()
    {
        using var client = GitHubUpdates.CreateClient();
        var release = await GitHubUpdates.FetchAsync(client, CancellationToken.None);
        Console.WriteLine($"Installed {GitHubUpdates.Installed}, published {release.Version}, URL {release.Download}");
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, release.Download));
        if (release.Hash.Length > 0)
        {
            Assert.IsTrue((int)head.StatusCode is 302 or 307);
            Assert.IsTrue(head.Headers.Location is { Scheme: "https", Host: "release-assets.githubusercontent.com" or "objects.githubusercontent.com" });
            return;
        }
        head.EnsureSuccessStatusCode();
        Assert.IsTrue(head.Content.Headers.ContentLength > 0);
    }
}
#endif
