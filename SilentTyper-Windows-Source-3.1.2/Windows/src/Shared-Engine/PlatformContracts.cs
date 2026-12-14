namespace SilentTyper.Core;

public interface IInputInjector
{
    InjectionResult PrepareForSession();
    InjectionResult Inject(InputAction action);
}

public interface IForegroundTargetService
{
    TargetDescriptor CaptureCurrentTarget();
    bool IsCurrent(TargetDescriptor target);
    bool StillExists(TargetDescriptor target);
}

public interface IPhysicalInputGuard : IDisposable
{
    event EventHandler? UnexpectedInput;
    bool IsActive { get; }
    bool Start();
    void Stop();
}

public interface ISystemSessionMonitor : IDisposable
{
    event EventHandler? Suspending;
}

public interface IStatusCueService
{
    bool Enabled { get; set; }
    void Started();
    void Paused();
    void Completed();
    void Stopped();
    void Error();
}

// Operating-system permission needed before SilentTyper can type.
// Windows needs none; macOS needs Accessibility.
public interface IPermissionService
{
    bool HasRequiredPermissions { get; }
    void RequestPermissions();
    void ResetPermissions();
}

public sealed class NoPermissionsNeeded : IPermissionService
{
    public bool HasRequiredPermissions => true;
    public void RequestPermissions() { }
    public void ResetPermissions() { }
}

public interface IGlobalHotkeyService : IDisposable
{
    event EventHandler<HotkeyCommand>? CommandPressed;
    bool Register(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage);
}
