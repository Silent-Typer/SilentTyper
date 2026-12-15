using System.Diagnostics;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSPermissionService : IPermissionService
{
    private static readonly Lazy<string?> Identifier = new(NativeMethods.MainBundleIdentifier);
    public static bool IsDevelopment => OperatingSystem.IsMacOS() && Identifier.Value == "com.silenttyper.app.dev";
    public static string AppName => IsDevelopment ? "SilentTyper Dev" : "SilentTyper";
    public static string InstallPath => $"/Applications/{AppName}.app";
    private const string AccessibilitySettings =
        "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility";

    public static string? RunningBundle => BundlePath(Environment.ProcessPath);
    internal static string? BundlePath(string? executable)
    {
        const string suffix = "/Contents/MacOS/SilentTyper";
        return executable != null && executable.EndsWith(".app" + suffix, StringComparison.Ordinal)
            ? executable[..^suffix.Length] : null;
    }

    public bool HasRequiredPermissions => IsTrusted();
    internal static bool IsTrusted() => CheckAccess() == Access.Granted;
    public enum Access { AccessibilityDenied, PostingOnly, PostingDenied, Granted, CheckFailed }

    public static Access CheckAccess() =>
        CheckAccess(NativeMethods.AXIsProcessTrusted, NativeMethods.CGPreflightPostEventAccess);

    internal static Access CheckAccess(Func<bool> trusted, Func<bool> posting)
    {
        try
        {
            return (trusted(), posting()) switch
            {
                (true, true) => Access.Granted,
                (true, false) => Access.PostingDenied,
                (false, true) => Access.PostingOnly,
                (false, false) => Access.AccessibilityDenied
            };
        }
        catch (Exception)
        {
            return Access.CheckFailed;
        }
    }

    public static string Describe(Access access) => access switch
    {
        Access.PostingOnly => $"macOS allows sending keys but denies Accessibility for {AppName}. Use Show in Finder to select this copy in Accessibility, then check again.",
        Access.PostingDenied => $"Accessibility is on for {AppName}. macOS still blocks sending keys. Check again, then quit and reopen this copy if still blocked.",
        Access.CheckFailed => "Couldn’t check macOS access. Try again or quit and reopen SilentTyper.",
        Access.Granted => $"Accessibility and keyboard posting are enabled for {AppName}.",
        _ => $"Enable {AppName} in Privacy & Security → Accessibility. Use Show in Finder to add this copy with +. A different build may have its own grant."
    };

    private Access? _prompted;
    public void RequestPermissions()
    {
        var access = CheckAccess();
        if (access == Access.Granted) return;
        if (_prompted != access)
        {
            _prompted = access;
            try
            {
                if (access is Access.AccessibilityDenied or Access.PostingOnly) NativeMethods.PromptForAccessibility();
                if (access == Access.PostingDenied) NativeMethods.CGRequestPostEventAccess();
            }
            catch (Exception) { /* Settings remains available without the prompt. */ }
        }
        Open(AccessibilitySettings);
    }

    public static bool Reveal() => Environment.ProcessPath is { } path && Open("-R", RunningBundle ?? path);

    public static bool ScheduleRestart()
    {
        if (RunningBundle != InstallPath) return false;
        try
        {
            var info = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("""
                for i in $(/usr/bin/seq 1 300); do
                  if ! kill -0 "$1" 2>/dev/null; then exec /usr/bin/open "$2"; fi
                  /bin/sleep .1
                done
                exit 1
                """);
            info.ArgumentList.Add("restart");
            info.ArgumentList.Add(Environment.ProcessId.ToString());
            info.ArgumentList.Add(InstallPath);
            using var process = Process.Start(info);
            return process != null;
        }
        catch (Exception) { return false; }
    }

    private static bool Open(params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            foreach (var argument in arguments) info.ArgumentList.Add(argument);
            using var process = Process.Start(info);
            return process != null;
        }
        catch (Exception) { return false; }
    }
}
