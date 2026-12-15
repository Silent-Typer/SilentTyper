using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.App.Services;

namespace SilentTyper.Platform.Windows.Tests;

[TestClass]
public sealed class InstallerTests
{
    private sealed class Assets(byte[] body, string host) : HttpMessageHandler
    {
        internal int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.IsNull(request.Headers.Authorization);
            if (++Requests == 1)
            {
                var move = new HttpResponseMessage(HttpStatusCode.Found);
                move.Headers.Location = new Uri($"https://{host}/asset");
                return Task.FromResult(move);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }

    private static PublishedBuild Offer(byte[] body, string version = "9.0.0")
    {
        var json = JsonSerializer.Serialize(new
        {
            tag_name = "v" + version, draft = false, prerelease = false,
            assets = new[] { new {
                name = $"SilentTyper-{version}-{GitHubUpdates.Platform}.tar.gz",
                digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(body)),
                size = body.Length, browser_download_url = "https://other.example/"
            } }
        });
        return GitHubUpdates.ReadRelease(json, GitHubUpdates.Platform);
    }

    [TestMethod]
    public void RequireExactDeveloperTeamInSigningRule()
    {
        var requirement = UpdateInstaller.PublisherRequirement("A123456789");
        StringAssert.Contains(requirement, "anchor apple generic");
        StringAssert.Contains(requirement, "certificate leaf[subject.OU] = \"A123456789\"");
        foreach (var invalid in new[] { "", "A123456789\n", "team", "A123456789 or true" })
            Assert.ThrowsExactly<InvalidDataException>(() => UpdateInstaller.PublisherRequirement(invalid));
    }

    [TestMethod]
    public async Task RejectBadDigestRedirectAndReplayBeforeExtracting()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var asset = Offer([1, 2]);
            Assert.IsTrue(asset.Download.AbsoluteUri.StartsWith(GitHubUpdates.Releases, StringComparison.Ordinal));
            foreach (var host in new[] { "other.example", "release-assets.githubusercontent.com" })
            {
                var handler = new Assets([1, 3], host);
                using var http = new HttpClient(handler);
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                    UpdateInstaller.StageAsync(http, asset, dir.FullName, default));
                Assert.AreEqual(host == "other.example" ? 1 : 2, handler.Requests);
                Assert.AreEqual(0, dir.GetFileSystemInfos().Length);
                await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                    UpdateInstaller.StageAsync(http, Offer([1], "1.0.0"), dir.FullName, default));
            }
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void OnlyExtractRegularFilesInsideStage()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var path in new[] { "../escape", "a/../escape", "C:/bad", "/bad", "bad\\file", "nul.txt", "link", "safe/path.exe" })
            {
                using var data = new MemoryStream();
                using (var zip = new GZipStream(data, CompressionMode.Compress, true))
                using (var tar = new TarWriter(zip, TarEntryFormat.Ustar))
                    tar.WriteEntry(path == "link" ? new UstarTarEntry(TarEntryType.SymbolicLink, path) { LinkName = "../outside" } :
                        new UstarTarEntry(TarEntryType.RegularFile, path) { DataStream = new MemoryStream([42]) });
                data.Position = 0;
                var target = Path.Combine(dir.FullName, "target");
                if (path.StartsWith("safe/"))
                {
                    UpdateInstaller.Extract(data, target, default);
                    Assert.AreEqual(42, File.ReadAllBytes(Path.Combine(target, path))[0]);
                }
                else Assert.ThrowsExactly<InvalidDataException>(() => UpdateInstaller.Extract(data, target, default));
            }
        }
        finally { dir.Delete(true); }
    }

#if PACKAGE_TEST
    [TestMethod]
    public async Task StageBuiltReleaseThroughSimulatedGitHubRedirect()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var bytes = File.ReadAllBytes(Environment.GetEnvironmentVariable("ST_PACKAGE")!);
            var build = Offer(bytes, Environment.GetEnvironmentVariable("ST_VERSION")!);
            using var http = new HttpClient(new Assets(bytes, "release-assets.githubusercontent.com"));
            await UpdateInstaller.StageAsync(http, build, dir.FullName, default);
            Assert.IsFalse(File.Exists(Path.Combine(dir.FullName, "payload")));
            var folder = OperatingSystem.IsMacOS() ? "SilentTyper.app" : "SilentTyper";
            Assert.IsTrue(Directory.Exists(Path.Combine(dir.FullName, folder)));
        }
        finally { dir.Delete(true); }
    }
#endif
}
