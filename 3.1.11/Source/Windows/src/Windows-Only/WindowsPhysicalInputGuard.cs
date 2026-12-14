using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows;

public sealed class WindowsPhysicalInputGuard : IPhysicalInputGuard
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly ConcurrentDictionary<uint, byte> _blockedKeys = new();
    private readonly NativeMethods.HookProcedure _keyboardProcedure;
    private readonly NativeMethods.HookProcedure _mouseProcedure;
    private readonly IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> _allowedHotkeys;
    private readonly bool _monitorMouse;
    private Thread? _thread;
    private uint _threadId;
    private nint _keyboardHook;
    private nint _mouseHook;
    private int _unexpectedRaised;
    private bool _disposed;

    public WindowsPhysicalInputGuard(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> allowedHotkeys, bool monitorMouse = true)
    {
        _allowedHotkeys = allowedHotkeys;
        _monitorMouse = monitorMouse;
        _keyboardProcedure = KeyboardHook;
        _mouseProcedure = MouseHook;
    }

    public event EventHandler? UnexpectedInput;
    public bool IsActive { get; private set; }
    public string LastUnexpectedInputDescription { get; private set; } = "None";

    public bool Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsActive)
        {
            return true;
        }

        _ready.Reset();
        _blockedKeys.Clear();
        Interlocked.Exchange(ref _unexpectedRaised, 0);
        LastUnexpectedInputDescription = "None";
        _thread = new Thread(HookMessageLoop)
        {
            IsBackground = true,
            Name = "SilentTyper physical input guard"
        };
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(2)) || _keyboardHook == 0 || (_monitorMouse && _mouseHook == 0))
        {
            Stop();
            return false;
        }

        IsActive = true;
        return true;
    }

    public void Stop()
    {
        if (_thread is null)
        {
            IsActive = false;
            return;
        }

        NativeMethods.PostThreadMessage(_threadId, NativeMethods.WmQuit, 0, 0);
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _thread = null;
        IsActive = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
        _ready.Dispose();
    }

    private void HookMessageLoop()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.PmNoRemove);
        _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, _keyboardProcedure, 0, 0);
        if (_monitorMouse)
        {
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WhMouseLl, _mouseProcedure, 0, 0);
        }
        _ready.Set();

        while (NativeMethods.GetMessage(out var message, 0, 0, 0) > 0)
        {
            NativeMethods.TranslateMessage(message);
            NativeMethods.DispatchMessage(message);
        }

        if (_keyboardHook != 0) NativeMethods.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != 0) NativeMethods.UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = 0;
        _mouseHook = 0;
    }

    private nint KeyboardHook(int code, nuint wParam, nint lParam)
    {
        if (code < 0)
        {
            return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
        }

        var data = Marshal.PtrToStructure<NativeMethods.KeyboardHookData>(lParam);
        if (data.ExtraInfo == NativeMethods.MessageExtraInfoMarker)
        {
            return 0;
        }

        var message = (uint)wParam;
        var isDown = message is NativeMethods.WmKeyDown or NativeMethods.WmSysKeyDown;
        var isUp = message is NativeMethods.WmKeyUp or NativeMethods.WmSysKeyUp;
        if (!isDown && !isUp)
        {
            return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
        }

        if (_blockedKeys.ContainsKey(data.VirtualKey))
        {
            if (isUp) _blockedKeys.TryRemove(data.VirtualKey, out _);
            return 1;
        }

        if (IsModifier(data.VirtualKey) || IsAllowedHotkey(data.VirtualKey))
        {
            return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
        }

        if (isDown)
        {
            _blockedKeys.TryAdd(data.VirtualKey, 0);
            LastUnexpectedInputDescription = $"Keyboard VK=0x{data.VirtualKey:X2} scan=0x{data.ScanCode:X2} flags=0x{data.Flags:X}";
            RaiseUnexpectedInput();
            return 1;
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    private nint MouseHook(int code, nuint wParam, nint lParam)
    {
        if (code >= 0 && (uint)wParam is NativeMethods.WmLButtonDown or NativeMethods.WmRButtonDown or
            NativeMethods.WmMButtonDown or NativeMethods.WmXButtonDown or NativeMethods.WmMouseWheel or NativeMethods.WmMouseHWheel)
        {
            LastUnexpectedInputDescription = $"Mouse message=0x{(uint)wParam:X}";
            RaiseUnexpectedInput();
            return 1;
        }

        return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    private bool IsAllowedHotkey(uint virtualKey)
    {
        foreach (var gesture in _allowedHotkeys.Values)
        {
            if (!WindowsGlobalHotkeyService.TryGetVirtualKey(gesture.Key, out var expected) || expected != virtualKey)
            {
                continue;
            }

            var current = CurrentModifiers();
            if ((current & gesture.Modifiers) == gesture.Modifiers)
            {
                return true;
            }
        }

        return false;
    }

    private static HotkeyModifiers CurrentModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        if (IsDown(0x11)) modifiers |= HotkeyModifiers.Control;
        if (IsDown(0x12)) modifiers |= HotkeyModifiers.Alt;
        if (IsDown(0x10)) modifiers |= HotkeyModifiers.Shift;
        if (IsDown(0x5B) || IsDown(0x5C)) modifiers |= HotkeyModifiers.Windows;
        return modifiers;
    }

    private static bool IsDown(int virtualKey) => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static bool IsModifier(uint virtualKey) => virtualKey is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    private void RaiseUnexpectedInput()
    {
        if (Interlocked.Exchange(ref _unexpectedRaised, 1) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ => UnexpectedInput?.Invoke(this, EventArgs.Empty));
        }
    }
}
