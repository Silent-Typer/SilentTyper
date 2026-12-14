using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public static class MacOSApplication
{
    public static void SetDockIcon() => NativeMethods.SetDockIcon();
}

public sealed class MacOSSystemSessionMonitor : ISystemSessionMonitor
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly NativeMethods.PowerCallback _callback;
    private readonly Thread _thread;
    private nint _runLoop;
    private nint _notificationPort;
    private uint _notifier;
    private uint _rootPort;
    private volatile bool _disposed;

    public MacOSSystemSessionMonitor()
    {
        _callback = HandlePowerMessage;
        _thread = new Thread(PowerEventLoop)
        {
            IsBackground = true,
            Name = "SilentTyper power monitor"
        };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(2));
    }

    public event EventHandler? Suspending;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var runLoop = Interlocked.Exchange(ref _runLoop, 0);
        if (runLoop != 0) NativeMethods.CFRunLoopStop(runLoop);
        if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromSeconds(2));
        if (!_thread.IsAlive) _ready.Dispose();
    }

    private void PowerEventLoop()
    {
        try { MonitorPower(); }
        catch (Exception error)
        {
            // A failure on a background thread would terminate the desktop process.
            Console.Error.WriteLine($"Power monitoring unavailable: {error}");
            _ready.Set();
        }
    }

    private void MonitorPower()
    {
        nint mode = 0;
        try
        {
            _rootPort = NativeMethods.IORegisterForSystemPower(
                0,
                out _notificationPort,
                _callback,
                out _notifier);
            if (_rootPort == 0 || _notificationPort == 0)
            {
                _ready.Set();
                return;
            }

            var source = NativeMethods.IONotificationPortGetRunLoopSource(_notificationPort);
            mode = NativeMethods.CFStringCreateWithCString(
                0,
                "kCFRunLoopDefaultMode",
                NativeMethods.CfStringEncodingUtf8);
            if (source == 0 || mode == 0)
            {
                _ready.Set();
                return;
            }

            _runLoop = NativeMethods.CFRunLoopGetCurrent();
            NativeMethods.CFRunLoopAddSource(_runLoop, source, mode);
            _ready.Set();
            if (!_disposed) NativeMethods.CFRunLoopRun();
        }
        finally
        {
            Interlocked.Exchange(ref _runLoop, 0);
            if (_notifier != 0)
            {
                NativeMethods.IODeregisterForSystemPower(ref _notifier);
            }

            if (_notificationPort != 0)
            {
                NativeMethods.IONotificationPortDestroy(_notificationPort);
                _notificationPort = 0;
            }

            if (_rootPort != 0)
            {
                NativeMethods.IOServiceClose(_rootPort);
                _rootPort = 0;
            }

            if (mode != 0) NativeMethods.CFRelease(mode);
            _ready.Set();
        }
    }

    private void HandlePowerMessage(nint referenceContext, uint service, uint messageType, nint messageArgument)
    {
        if (messageType == NativeMethods.IoMessageSystemWillSleep)
        {
            Suspending?.Invoke(this, EventArgs.Empty);
        }

        if (messageType is NativeMethods.IoMessageCanSystemSleep or NativeMethods.IoMessageSystemWillSleep)
        {
            NativeMethods.IOAllowPowerChange(_rootPort, messageArgument);
        }
    }
}

public sealed class MacOSStatusCueService : IStatusCueService
{
    public bool Enabled { get; set; } = true;

    public void Started() => Beep();
    public void Paused() => Beep();
    public void Completed() => Beep();
    public void Stopped() => Beep();
    public void Error() => Beep();

    private void Beep()
    {
        if (Enabled) NativeMethods.NSBeep();
    }
}
