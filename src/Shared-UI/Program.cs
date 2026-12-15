using System.Diagnostics;
#if !MACOS
using System.Runtime.InteropServices;
#endif
using Avalonia;
using Avalonia.Media;

namespace SilentTyper.App;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    public static void Main(string[] args)
    {
        var allowMultiple = Environment.GetEnvironmentVariable("SILENTTYPER_LAUNCH_TEST") == "1" &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SILENTTYPER_DATA_DIRECTORY")) &&
            args.Contains("--allow-multiple", StringComparer.OrdinalIgnoreCase);
        var applicationArguments = args
            .Where(argument => !string.Equals(argument, "--allow-multiple", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var mutexName = OperatingSystem.IsWindows()
            ? "Local\\SilentTyper.Desktop.SingleInstance"
            : "SilentTyper.Desktop.SingleInstance";
        _singleInstanceMutex = new Mutex(true, mutexName, out var ownsMutex);
        if (!allowMultiple && (!ownsMutex || (OperatingSystem.IsWindows() && HasAnotherSilentTyperProcess())))
        {
#if MACOS
            Console.Error.WriteLine("Another SilentTyper is already running. Quit it before opening a new copy.");
#else
            MessageBox(
                0,
                "Another SilentTyper is already running, possibly in the system tray. Quit that instance before opening this one. This prevents an older window from keeping the hotkeys and typing a stale draft.",
                "SilentTyper is already open",
                0x00000030);
#endif
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(applicationArguments);
        }
        catch (Exception error)
        {
            Services.DiagnosticLog.Write("Application failed", error);
            throw;
        }
        finally
        {
            if (ownsMutex) _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "avares://SilentTyper/Assets/Geist#Geist" })
            .LogToTrace();

    private static bool HasAnotherSilentTyperProcess()
    {
        var currentProcessId = Environment.ProcessId;
        return Process.GetProcessesByName("SilentTyper").Any(process =>
        {
            using (process)
            {
                return process.Id != currentProcessId;
            }
        });
    }

#if !MACOS
    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint window, string text, string caption, uint type);
#endif
}
