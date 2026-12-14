using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows;

public sealed class WindowsGlobalHotkeyService : IGlobalHotkeyService
{
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> _hotkeys = new Dictionary<HotkeyCommand, HotkeyGesture>();
    private uint _threadId;
    private bool _disposed;

    public WindowsGlobalHotkeyService()
    {
        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "SilentTyper global hotkeys"
        };
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(3)))
        {
            throw new InvalidOperationException("The global hotkey service did not start.");
        }
    }

    public event EventHandler<HotkeyCommand>? CommandPressed;

    public bool Register(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Validate(hotkeys, out errorMessage))
        {
            return false;
        }

        var completed = new ManualResetEventSlim();
        var success = false;
        var error = string.Empty;
        Enqueue(() =>
        {
            var previous = _hotkeys;
            UnregisterAll(previous.Keys);
            var registered = new List<HotkeyCommand>();
            foreach (var pair in hotkeys)
            {
                if (!TryGetVirtualKey(pair.Value.Key, out var virtualKey) ||
                    !NativeMethods.RegisterHotKey(0, (int)pair.Key, ToNativeModifiers(pair.Value.Modifiers) | NativeMethods.ModNoRepeat, virtualKey))
                {
                    error = $"Windows could not register {pair.Value}. Another application may already use it.";
                    UnregisterAll(registered);
                    foreach (var old in previous)
                    {
                        NativeMethods.RegisterHotKey(0, (int)old.Key, ToNativeModifiers(old.Value.Modifiers) | NativeMethods.ModNoRepeat, GetVirtualKey(old.Value.Key));
                    }

                    _hotkeys = previous;
                    completed.Set();
                    return;
                }

                registered.Add(pair.Key);
            }

            _hotkeys = new Dictionary<HotkeyCommand, HotkeyGesture>(hotkeys);
            success = true;
            completed.Set();
        });

        if (!completed.Wait(TimeSpan.FromSeconds(3)))
        {
            errorMessage = "Timed out while registering global hotkeys.";
            return false;
        }

        errorMessage = error;
        return success;
    }

    public static bool Validate(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage)
    {
        var required = Enum.GetValues<HotkeyCommand>();
        if (required.Any(command => !hotkeys.ContainsKey(command)))
        {
            errorMessage = "Start, Resume, Pause, and Emergency Stop hotkeys are all required.";
            return false;
        }

        foreach (var gesture in hotkeys.Values)
        {
            if (gesture.Modifiers == HotkeyModifiers.None)
            {
                errorMessage = $"{gesture.Key} needs at least one modifier key.";
                return false;
            }

            if (!TryGetVirtualKey(gesture.Key, out _))
            {
                errorMessage = $"{gesture.Key} is not a supported hotkey key.";
                return false;
            }
        }

        if (hotkeys.Values.Distinct().Count() != hotkeys.Count)
        {
            errorMessage = "Each command needs a different hotkey.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    internal static bool TryGetVirtualKey(string key, out uint virtualKey)
    {
        var normalized = key.Trim().ToUpperInvariant();
        if (normalized.Length == 1 && normalized[0] is >= 'A' and <= 'Z')
        {
            virtualKey = normalized[0];
            return true;
        }

        if (normalized.Length == 1 && normalized[0] is >= '0' and <= '9')
        {
            virtualKey = normalized[0];
            return true;
        }

        if (normalized.StartsWith('F') && int.TryParse(normalized.AsSpan(1), out var function) && function is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + function - 1);
            return true;
        }

        virtualKey = normalized switch
        {
            "SPACE" => 0x20,
            "ESCAPE" => 0x1B,
            "INSERT" => 0x2D,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            _ => 0
        };
        return virtualKey != 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var completed = new ManualResetEventSlim();
        Enqueue(() =>
        {
            UnregisterAll(_hotkeys.Keys);
            completed.Set();
            NativeMethods.PostThreadMessage(_threadId, NativeMethods.WmQuit, 0, 0);
        });
        completed.Wait(TimeSpan.FromSeconds(2));
        _thread.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
        completed.Dispose();
    }

    private void MessageLoop()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.PmNoRemove);
        _ready.Set();
        while (NativeMethods.GetMessage(out var message, 0, 0, 0) > 0)
        {
            if (message.Id == NativeMethods.WmAppCommand)
            {
                while (_work.TryDequeue(out var action))
                {
                    action();
                }
            }
            else if (message.Id == NativeMethods.WmHotkey && Enum.IsDefined((HotkeyCommand)(int)message.WParam))
            {
                var command = (HotkeyCommand)(int)message.WParam;
                ThreadPool.QueueUserWorkItem(_ => CommandPressed?.Invoke(this, command));
            }

            NativeMethods.TranslateMessage(message);
            NativeMethods.DispatchMessage(message);
        }
    }

    private void Enqueue(Action action)
    {
        _work.Enqueue(action);
        if (!NativeMethods.PostThreadMessage(_threadId, NativeMethods.WmAppCommand, 0, 0))
        {
            throw new InvalidOperationException("The global hotkey message loop is unavailable.");
        }
    }

    private static uint ToNativeModifiers(HotkeyModifiers modifiers) => (uint)modifiers;

    private static uint GetVirtualKey(string key) =>
        TryGetVirtualKey(key, out var value) ? value : throw new ArgumentException($"Unsupported key: {key}", nameof(key));

    private static void UnregisterAll(IEnumerable<HotkeyCommand> commands)
    {
        foreach (var command in commands)
        {
            NativeMethods.UnregisterHotKey(0, (int)command);
        }
    }
}
