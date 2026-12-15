using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SilentTyper.App.Services;

internal static class UpdateInstaller
{
    private static readonly bool Mac = OperatingSystem.IsMacOS();
    private static readonly string Entry = Mac ? "Contents/MacOS/SilentTyper" : "SilentTyper.exe";

    internal static async Task InstallAsync(PublishedBuild build, CancellationToken token)
    {
#if MACOS
        if (SilentTyper.Platform.MacOS.MacOSPermissionService.IsDevelopment)
            throw new NotSupportedException();
#endif
        var exe = new FileInfo(Environment.ProcessPath!);
        var folder = (Mac ? exe.Directory?.Parent?.Parent : exe.Directory) ?? throw new InvalidDataException();
        if (folder.Name != (Mac ? "SilentTyper.app" : "SilentTyper") || folder.LinkTarget != null ||
            Path.GetFullPath(Path.Combine(folder.FullName, Entry)) != exe.FullName ||
            (!Mac && File.ReadAllText(Path.Combine(folder.FullName, "SilentTyper.version")).Trim() != GitHubUpdates.Installed.ToString()))
            throw new InvalidDataException();
        string? team = null;
        if (Mac)
        {
            if (folder.FullName != "/Applications/SilentTyper.app")
                throw new DirectoryNotFoundException();
            team = await Task.Run(() =>
            {
                if (ReadInfo(folder.FullName, "CFBundleIdentifier") != "com.silenttyper.app")
                    throw new NotSupportedException();
                return VerifyBundle(folder.FullName, GitHubUpdates.Installed);
            }, token).ConfigureAwait(false);
            if (team == null) throw new InvalidDataException();
        }
        string stage = Path.Combine(folder.Parent!.FullName, ".SilentTyper-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsMacOS()) Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        else Directory.CreateDirectory(stage);
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SilentTyper");
            await StageAsync(client, build, stage, token).ConfigureAwait(false);
            if (Mac)
            {
                var candidate = Path.Combine(stage, "SilentTyper.app");
                if (ReadInfo(candidate, "CFBundleIdentifier") != "com.silenttyper.app" ||
                    ReadInfo(candidate, "SilentTyperTeam") != team ||
                    VerifyBundle(folder.FullName, GitHubUpdates.Installed) != team)
                    throw new InvalidDataException();
                Verify("/usr/sbin/spctl", "--assess", "--type", "execute", candidate);
            }
            token.ThrowIfCancellationRequested();
            StartSwap(folder.FullName, stage, Environment.ProcessId);
        }
        catch
        {
            Directory.Delete(stage, true);
            throw;
        }
    }

    internal static async Task StageAsync(HttpClient client, PublishedBuild build, string stage, CancellationToken token)
    {
        if (build.Version <= GitHubUpdates.Installed || build.Size is <= 0 or > GitHubUpdates.Limit ||
            build.Download.AbsoluteUri != $"{GitHubUpdates.Releases}v{build.Version}/SilentTyper-{build.Version}-{GitHubUpdates.Platform}.tar.gz")
            throw new InvalidDataException();
        var target = Path.Combine(stage, Mac ? "SilentTyper.app" : "SilentTyper");
        using var first = await client.GetAsync(build.Download, HttpCompletionOption.ResponseHeadersRead, token);
        var location = first.Headers.Location;
        if (location is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "",
            Host: "release-assets.githubusercontent.com" or "objects.githubusercontent.com" } ||
            (int)first.StatusCode is not (302 or 307)) throw new InvalidDataException();
        using var response = await client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(token);
        await using var file = new FileStream(Path.Combine(stage, "payload"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        var buffer = new byte[65536];
        int count;
        while ((count = await input.ReadAsync(buffer, token)) > 0)
        {
            if (file.Length + count > build.Size) throw new InvalidDataException();
            await file.WriteAsync(buffer.AsMemory(0, count), token);
        }
        file.Position = 0;
        if (file.Length != build.Size ||
            Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token)) != build.Hash)
            throw new InvalidDataException();
        file.Position = 0;
        Extract(file, target, token);
        if (OperatingSystem.IsMacOS())
        {
            var exe = Path.Combine(target, Entry);
            File.SetUnixFileMode(exe, (UnixFileMode)493);
            VerifyBundle(target, build.Version);
        }
        else if (!File.Exists(Path.Combine(target, Entry)) ||
                 File.ReadAllText(Path.Combine(target, "SilentTyper.version")).Trim() != build.Version.ToString())
            throw new InvalidDataException();
    }

    private static string ReadInfo(string bundle, string key) =>
        Verify("/usr/bin/plutil", "-extract", key, "raw", "-expect", "string",
            "-o", "-", Path.Combine(bundle, "Contents/Info.plist"));

    internal static string PublisherRequirement(string team)
    {
        if (!Regex.IsMatch(team, @"\A[A-Z0-9]{10}\z")) throw new InvalidDataException();
        return $"""identifier "com.silenttyper.app" and anchor apple generic and certificate leaf[subject.OU] = "{team}" and certificate leaf[field.1.2.840.113635.100.6.1.13] exists""";
    }

    private static string? VerifyBundle(string bundle, Version version)
    {
        if (ReadInfo(bundle, "CFBundleExecutable") != "SilentTyper" ||
            ReadInfo(bundle, "CFBundleVersion") != version.ToString() ||
            ReadInfo(bundle, "CFBundleShortVersionString") != version.ToString())
            throw new InvalidDataException();
        var id = ReadInfo(bundle, "CFBundleIdentifier");
        string? team = id switch
        {
            "com.silenttyper.app.dev" => null,
            "com.silenttyper.app" => ReadInfo(bundle, "SilentTyperTeam"),
            _ => throw new InvalidDataException()
        };
        var requirement = team == null ? "identifier \"com.silenttyper.app.dev\"" : PublisherRequirement(team);
        Verify("/usr/bin/codesign", "--verify", "--deep", "--strict", "-R=" + requirement, bundle);
        return team;
    }

    private static string Verify(string tool, params string[] args)
    {
        var info = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill();
            throw new InvalidDataException();
        }
        var result = output.GetAwaiter().GetResult().Trim();
        if (process.ExitCode != 0)
            throw new InvalidDataException();
        return result;
    }

    internal static void Extract(Stream stream, string target, CancellationToken token)
    {
        using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
        using var tar = new TarReader(gzip);
        int files = 0;
        long remaining = 512 * 1024 * 1024;
        while (tar.GetNextEntry() is { } item)
        {
            token.ThrowIfCancellationRequested();
            if (++files > 4096 || item.EntryType != TarEntryType.RegularFile || item.Format != TarEntryFormat.Ustar ||
                item.Length > remaining || item.Name.Split('/').Any(part =>
                    !Regex.IsMatch(part, @"\A[a-zA-Z0-9_.+-]+\z") || part.EndsWith('.') ||
                    Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|LPT\d|COM\d)(\.|$)", RegexOptions.IgnoreCase)))
                throw new InvalidDataException();
            remaining -= item.Length;
            var path = Path.Combine(target, item.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            item.DataStream?.CopyTo(output);
            if (output.Length != item.Length) throw new InvalidDataException();
        }
        if (files == 0) throw new InvalidDataException();
    }

    // Only local, constant commands run. Paths are arguments or environment values.
    internal static void StartSwap(string current, string stage, int pid)
    {
        var info = new ProcessStartInfo
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = stage
        };
        if (Mac)
        {
            info.FileName = "/bin/sh";
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("""
                for i in $(/usr/bin/seq 1 300); do
                  kill -0 "$1" 2>/dev/null || break
                  /bin/sleep .1
                done
                kill -0 "$1" 2>/dev/null && exit 1
                [ -d "$2" ] && [ ! -L "$2" ] && [ ! -e Previous ] || exit 1
                [ "$(/usr/bin/plutil -extract CFBundleVersion raw -o - "$2/Contents/Info.plist")" = "$3" ] || exit 1
                [ -d SilentTyper.app ] && [ ! -L SilentTyper.app ] || exit 1
                /bin/mv "$2" Previous || exit 1
                if ! /bin/mv SilentTyper.app "$2" || ! /usr/bin/open -n "$2"; then
                  [ ! -e "$2" ] || /bin/mv "$2" Failed || exit 1
                  /bin/mv Previous "$2" && /usr/bin/open -n "$2"
                  exit 1
                fi
                """);
            info.ArgumentList.Add("update");
            info.ArgumentList.Add(pid.ToString());
            info.ArgumentList.Add(current);
            info.ArgumentList.Add(GitHubUpdates.Installed.ToString());
        }
        else
        {
            info.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            info.Environment["ST_CURRENT"] = current;
            info.Environment["ST_PID"] = pid.ToString();
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-NonInteractive");
            info.ArgumentList.Add("-Command");
            info.ArgumentList.Add("""
                $ErrorActionPreference = 'Stop'
                $parent = Get-Process -Id $env:ST_PID -ErrorAction SilentlyContinue
                if ($parent -and !$parent.WaitForExit(30000)) { exit 1 }
                $app = $env:ST_CURRENT
                $backup = Join-Path $pwd 'Previous'
                $exe = Join-Path $app 'SilentTyper.exe'
                [IO.Directory]::Move($app, $backup)
                try {
                    [IO.Directory]::Move((Join-Path $pwd 'SilentTyper'), $app)
                    Start-Process -FilePath $exe -WorkingDirectory $app
                } catch {
                    if (Test-Path -LiteralPath $app) { [IO.Directory]::Move($app, (Join-Path $pwd 'Failed')) }
                    [IO.Directory]::Move($backup, $app)
                    Start-Process -FilePath $exe -WorkingDirectory $app
                }
                """);
        }
        using var helper = Process.Start(info) ?? throw new IOException();
    }
}
