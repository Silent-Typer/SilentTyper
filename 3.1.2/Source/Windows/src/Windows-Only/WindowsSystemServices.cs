using Microsoft.Win32;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows;

public sealed class WindowsSystemSessionMonitor : ISystemSessionMonitor
{
    private bool _disposed;

    public WindowsSystemSessionMonitor()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;
    }

    public event EventHandler? Suspending;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs eventArgs)
    {
        if (eventArgs.Mode == PowerModes.Suspend)
        {
            Suspending?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs eventArgs) =>
        Suspending?.Invoke(this, EventArgs.Empty);
}

public sealed class WindowsStatusCueService : IStatusCueService
{
    public bool Enabled { get; set; } = true;

    public void Started() => Beep(0x00000040);
    public void Paused() => Beep(0x00000030);
    public void Completed() => Beep(0x00000040);
    public void Stopped() => Beep(0x00000000);
    public void Error() => Beep(0x00000010);

    private void Beep(uint type)
    {
        if (Enabled) NativeMethods.MessageBeep(type);
    }
}
