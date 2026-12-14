using System.Diagnostics;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

// SilentTyper only needs ONE macOS permission: Accessibility. It lets the app
// send key presses and watch for your own keyboard/mouse while typing.
// (Older versions also asked for Input Monitoring, which caused confusing
// half-granted states. That is no longer needed.)
public sealed class MacOSPermissionService : IPermissionService
{
    private const string BundleId = "com.silenttyper.app";
    private const string AccessibilitySettings =
        "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility";

    public bool HasRequiredPermissions => IsTrusted();

    public void RequestPermissions()
    {
        Prompt();
        OpenSettings();
    }

    // Fixes the classic "switch is on but it still doesn't work" problem: after
    // the app is rebuilt or moved, macOS keeps a stale entry for the old copy.
    // Removing it makes macOS add a fresh entry for this copy.
    public void ResetPermissions()
    {
        RunQuietly("/usr/bin/tccutil", $"reset Accessibility {BundleId}");
        Prompt();
        OpenSettings();
    }

    internal static bool IsTrusted() => CheckAccess() == Access.Granted;

    public enum Access { AccessibilityDenied, PostingDenied, Granted, CheckFailed }

    public static Access CheckAccess()
    {
        try
        {
            if (!NativeMethods.AXIsProcessTrusted()) return Access.AccessibilityDenied;
            return NativeMethods.CGPreflightPostEventAccess() ? Access.Granted : Access.PostingDenied;
        }
        catch (Exception)
        {
            return Access.CheckFailed;
        }
    }

    // Shows macOS's own prompt and adds SilentTyper to the Accessibility list,
    // so the user only has to flip the switch.
    internal static void Prompt()
    {
        try
        {
            if (NativeMethods.AXIsProcessTrusted()) NativeMethods.CGRequestPostEventAccess();
            else NativeMethods.PromptForAccessibility();
        }
        catch (Exception)
        {
            // Opening System Settings below still lets the user grant access.
        }
    }

    private static void OpenSettings() => RunQuietly("/usr/bin/open", AccessibilitySettings);

    private static void RunQuietly(string file, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            process?.WaitForExit(3000);
        }
        catch (Exception)
        {
        }
    }
}
