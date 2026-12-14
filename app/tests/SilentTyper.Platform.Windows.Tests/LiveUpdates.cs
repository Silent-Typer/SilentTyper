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
        using var downloadClient = new HttpClient();
        using var head = await downloadClient.SendAsync(new HttpRequestMessage(HttpMethod.Head, release.Download));
        head.EnsureSuccessStatusCode();
        Assert.IsTrue(head.Content.Headers.ContentLength > 0);
    }
}
#endif
