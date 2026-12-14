using SilentTyper.Core;
#if MACOS
using SilentTyper.Platform.MacOS;
#else
using SilentTyper.Platform.Windows;
#endif

namespace SilentTyper.App.Services;

// The only place that picks Windows or Mac parts. Everything else (the whole
// UI and typing engine) is shared, which is why both versions look and behave
// the same.
public sealed record DesktopServices(
    IInputInjector Injector,
    IForegroundTargetService Targets,
    IPhysicalInputGuard InputGuard,
    ISystemSessionMonitor SessionMonitor,
    IStatusCueService StatusCues,
    IGlobalHotkeyService Hotkeys,
    IPermissionService? PermissionService = null)
{
    public IPermissionService Permissions => PermissionService ?? new NoPermissionsNeeded();

    public static DesktopServices Create(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys)
    {
#if MACOS
        return new(new MacOSInputInjector(), new MacOSForegroundTargetService(),
            new MacOSPhysicalInputGuard(hotkeys), new MacOSSystemSessionMonitor(),
            new MacOSStatusCueService(), new MacOSGlobalHotkeyService(), new MacOSPermissionService());
#else
        return new(new WindowsInputInjector(), new WindowsForegroundTargetService(),
            new WindowsPhysicalInputGuard(hotkeys), new WindowsSystemSessionMonitor(),
            new WindowsStatusCueService(), new WindowsGlobalHotkeyService());
#endif
    }
}
