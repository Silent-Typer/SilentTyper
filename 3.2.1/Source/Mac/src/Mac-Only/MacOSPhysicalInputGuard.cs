using System.Collections.Concurrent;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSPhysicalInputGuard : IPhysicalInputGuard
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly ConcurrentDictionary<long, byte> _blockedKeys = new();
    private readonly NativeMethods.EventTapCallback _callback;
    private readonly IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> _allowedHotkeys;
    private readonly bool _monitorMouse;
    private Thread? _thread;
    private nint _eventTap;
    private nint _runLoop;
    private int _unexpectedRaised;
    private volatile bool _stopRequested;
    private bool _disposed;

    public MacOSPhysicalInputGuard(
        IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> allowedHotkeys,
        bool monitorMouse = true)
    {
        _allowedHotkeys = allowedHotkeys;
        _monitorMouse = monitorMouse;
        _callback = HandleEvent;
    }

    public event EventHandler? UnexpectedInput;
    private volatile bool _active;
    public bool IsActive { get => _active; private set => _active = value; }

    public bool Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsActive) return true;
        // An active (filtering) event tap only needs Accessibility, not Input Monitoring.
        if (!MacOSPermissionService.IsTrusted())
        {
            return false;
        }

        if (_thread is { IsAlive: true }) return false;
        _stopRequested = false;
        _ready.Reset();
        _blockedKeys.Clear();
        Interlocked.Exchange(ref _unexpectedRaised, 0);
        _thread = new Thread(EventLoop)
        {
            IsBackground = true,
            Name = "SilentTyper physical input guard"
        };
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(2)) || _eventTap == 0 || _runLoop == 0)
        {
            Stop();
            return false;
        }

        return IsActive;
    }

    public void Stop()
    {
        _stopRequested = true;
        var runLoop = Interlocked.Exchange(ref _runLoop, 0);
        if (runLoop != 0) NativeMethods.CFRunLoopStop(runLoop);
        var thread = _thread;
        if (thread is not null && Thread.CurrentThread != thread)
        {
            thread.Join(TimeSpan.FromSeconds(2));
        }

        if (thread is not { IsAlive: true }) _thread = null;
        IsActive = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
        if (_thread is null) _ready.Dispose();
    }

    private void EventLoop()
    {
        try { RunTap(); }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Input monitoring unavailable: {error}");
            _ready.Set();
        }
    }

    private void RunTap()
    {
        var mask = EventMask(NativeMethods.CgEventKeyDown) |
                   EventMask(NativeMethods.CgEventKeyUp) |
                   EventMask(NativeMethods.CgEventFlagsChanged);
        if (_monitorMouse)
        {
            mask |= EventMask(NativeMethods.CgEventLeftMouseDown) |
                    EventMask(NativeMethods.CgEventRightMouseDown) |
                    EventMask(NativeMethods.CgEventOtherMouseDown) |
                    EventMask(NativeMethods.CgEventScrollWheel);
        }

        var mode = NativeMethods.CFStringCreateWithCString(
            0,
            "kCFRunLoopDefaultMode",
            NativeMethods.CfStringEncodingUtf8);
        nint source = 0;
        try
        {
            _eventTap = NativeMethods.CGEventTapCreate(
                NativeMethods.CgEventTapSession,
                NativeMethods.CgHeadInsertEventTap,
                NativeMethods.CgEventTapDefault,
                mask,
                _callback,
                0);
            if (_eventTap == 0 || mode == 0)
            {
                _ready.Set();
                return;
            }

            source = NativeMethods.CFMachPortCreateRunLoopSource(0, _eventTap, 0);
            if (source == 0)
            {
                _ready.Set();
                return;
            }

            _runLoop = NativeMethods.CFRunLoopGetCurrent();
            NativeMethods.CFRunLoopAddSource(_runLoop, source, mode);
            NativeMethods.CGEventTapEnable(_eventTap, true);
            IsActive = true;
            _ready.Set();
            if (!_stopRequested) NativeMethods.CFRunLoopRun();
        }
        finally
        {
            IsActive = false;
            Interlocked.Exchange(ref _runLoop, 0);
            if (_eventTap != 0)
            {
                NativeMethods.CGEventTapEnable(_eventTap, false);
                NativeMethods.CFRelease(_eventTap);
                _eventTap = 0;
            }

            if (source != 0) NativeMethods.CFRelease(source);
            if (mode != 0) NativeMethods.CFRelease(mode);
            _ready.Set();
        }
    }

    private nint HandleEvent(nint proxy, uint type, nint eventReference, nint userData)
    {
        if (_stopRequested) return eventReference;
        if (type is NativeMethods.CgEventTapDisabledByTimeout or NativeMethods.CgEventTapDisabledByUserInput)
        {
            IsActive = false;
            RaiseUnexpectedInput();
            return eventReference;
        }

        if (NativeMethods.CGEventGetIntegerValueField(
                eventReference,
                NativeMethods.CgEventSourceUserData) == MacOSInputInjector.EventMarker ||
            NativeMethods.CGEventGetIntegerValueField(
                eventReference, NativeMethods.CgEventSourceUnixProcessId) == Environment.ProcessId)
        {
            return eventReference;
        }

        if (type == NativeMethods.CgEventFlagsChanged)
        {
            return eventReference;
        }

        if (type == NativeMethods.CgEventKeyUp)
        {
            var keyCode = NativeMethods.CGEventGetIntegerValueField(
                eventReference,
                NativeMethods.CgKeyboardEventKeycode);
            return _blockedKeys.TryRemove(keyCode, out _) ? 0 : eventReference;
        }

        if (type == NativeMethods.CgEventKeyDown)
        {
            var keyCode = NativeMethods.CGEventGetIntegerValueField(
                eventReference,
                NativeMethods.CgKeyboardEventKeycode);
            if (IsAllowedHotkey((uint)keyCode, NativeMethods.CGEventGetFlags(eventReference)))
            {
                return eventReference;
            }

            _blockedKeys.TryAdd(keyCode, 0);
            RaiseUnexpectedInput();
            return 0;
        }

        if (type is NativeMethods.CgEventLeftMouseDown or NativeMethods.CgEventRightMouseDown or
            NativeMethods.CgEventOtherMouseDown or NativeMethods.CgEventScrollWheel)
        {
            // Only exempt clicks identified by WindowServer as our own controls.
            if (type == NativeMethods.CgEventLeftMouseDown &&
                SessionPanel.IsControl(NativeMethods.CGEventGetIntegerValueField(eventReference, 91)))
                return eventReference;
            RaiseUnexpectedInput();
            return 0;
        }

        return eventReference;
    }

    private bool IsAllowedHotkey(uint keyCode, ulong flags)
    {
        var currentModifiers = ToHotkeyModifiers(flags);
        foreach (var gesture in _allowedHotkeys.Values)
        {
            if (MacOSGlobalHotkeyService.TryGetKeyCode(gesture.Key, out var expected) &&
                expected == keyCode &&
                (currentModifiers & gesture.Modifiers) == gesture.Modifiers)
            {
                return true;
            }
        }

        return false;
    }

    private static HotkeyModifiers ToHotkeyModifiers(ulong flags)
    {
        var result = HotkeyModifiers.None;
        if ((flags & NativeMethods.CgEventFlagMaskControl) != 0) result |= HotkeyModifiers.Control;
        if ((flags & NativeMethods.CgEventFlagMaskAlternate) != 0) result |= HotkeyModifiers.Alt;
        if ((flags & NativeMethods.CgEventFlagMaskShift) != 0) result |= HotkeyModifiers.Shift;
        if ((flags & NativeMethods.CgEventFlagMaskCommand) != 0) result |= HotkeyModifiers.Windows;
        return result;
    }

    private void RaiseUnexpectedInput()
    {
        if (Interlocked.Exchange(ref _unexpectedRaised, 1) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ => UnexpectedInput?.Invoke(this, EventArgs.Empty));
        }
    }

    private static ulong EventMask(uint eventType) => 1UL << (int)eventType;
}
