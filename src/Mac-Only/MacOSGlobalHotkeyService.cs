using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSGlobalHotkeyService : IGlobalHotkeyService
{
    private static readonly uint EventClassKeyboard = FourCc("keyb");
    private static readonly uint EventParamDirectObject = FourCc("----");
    private static readonly uint TypeEventHotKeyId = FourCc("hkid");
    private static readonly uint SilentTyperSignature = FourCc("STyp");

    private readonly NativeMethods.CarbonEventHandler _handler;
    private readonly Dictionary<HotkeyCommand, nint> _registrations = [];
    private IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> _hotkeys =
        new Dictionary<HotkeyCommand, HotkeyGesture>();
    private nint _handlerReference;
    private bool _disposed;

    public MacOSGlobalHotkeyService()
    {
        _handler = HandleEvent;
        var eventTypes = new[]
        {
            new NativeMethods.EventTypeSpec
            {
                EventClass = EventClassKeyboard,
                EventKind = NativeMethods.EventHotKeyPressed
            }
        };
        try
        {
            var target = NativeMethods.GetApplicationEventTarget();
            if (target == 0) return;
            var result = NativeMethods.InstallEventHandler(
                target, _handler,
                (uint)eventTypes.Length, eventTypes, 0, out _handlerReference);
            if (result != 0) _handlerReference = 0;
        }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
        {
            _handlerReference = 0;
        }
    }

    public bool HandlerInstalled => _handlerReference != 0;
    public event EventHandler<HotkeyCommand>? CommandPressed;

    public bool Register(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_handlerReference == 0)
        {
            errorMessage = "macOS global shortcuts unavailable. Use the window controls.";
            return false;
        }
        if (!Validate(hotkeys, out errorMessage))
        {
            return false;
        }

        var previous = _hotkeys;
        UnregisterAll();
        if (!TryRegisterSet(hotkeys, out errorMessage))
        {
            UnregisterAll();
            if (!TryRegisterSet(previous, out _))
            {
                UnregisterAll();
                _hotkeys = new Dictionary<HotkeyCommand, HotkeyGesture>();
                errorMessage = "Could not restore global shortcuts. Choose new combinations.";
                return false;
            }
            _hotkeys = previous;
            return false;
        }

        _hotkeys = new Dictionary<HotkeyCommand, HotkeyGesture>(hotkeys);
        return true;
    }

    public static bool Validate(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage)
    {
        var required = Enum.GetValues<HotkeyCommand>();
        if (required.Any(command => !hotkeys.ContainsKey(command)))
        {
            errorMessage = "Start, Pause, and Emergency Stop shortcuts are all required.";
            return false;
        }

        foreach (var gesture in hotkeys.Values)
        {
            if (gesture.Modifiers == HotkeyModifiers.None)
            {
                errorMessage = $"{gesture.Key} needs at least one modifier key.";
                return false;
            }

            if (!TryGetKeyCode(gesture.Key, out _))
            {
                errorMessage = $"{gesture.Key} is not a supported macOS shortcut key.";
                return false;
            }
        }

        if (hotkeys.Values.Distinct().Count() != hotkeys.Count)
        {
            errorMessage = "Each command needs a different shortcut.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    internal static bool TryGetKeyCode(string key, out uint keyCode)
    {
        keyCode = key.Trim().ToUpperInvariant() switch
        {
            "A" => 0, "S" => 1, "D" => 2, "F" => 3, "H" => 4, "G" => 5,
            "Z" => 6, "X" => 7, "C" => 8, "V" => 9, "B" => 11,
            "Q" => 12, "W" => 13, "E" => 14, "R" => 15, "Y" => 16, "T" => 17,
            "1" => 18, "2" => 19, "3" => 20, "4" => 21, "6" => 22, "5" => 23,
            "9" => 25, "7" => 26, "8" => 28, "0" => 29,
            "O" => 31, "U" => 32, "I" => 34, "P" => 35,
            "L" => 37, "J" => 38, "K" => 40, "N" => 45, "M" => 46,
            "SPACE" => 49, "ESCAPE" => 53,
            "F1" => 122, "F2" => 120, "F3" => 99, "F4" => 118,
            "F5" => 96, "F6" => 97, "F7" => 98, "F8" => 100,
            "F9" => 101, "F10" => 109, "F11" => 103, "F12" => 111,
            "F13" => 105, "F14" => 107, "F15" => 113, "F16" => 106,
            "F17" => 64, "F18" => 79, "F19" => 80, "F20" => 90,
            "HOME" => 115, "END" => 119, "PAGEUP" => 116, "PAGEDOWN" => 121,
            "INSERT" => 114,
            _ => uint.MaxValue
        };
        return keyCode != uint.MaxValue;
    }

    internal static uint ToCarbonModifiers(HotkeyModifiers modifiers)
    {
        uint result = 0;
        if (modifiers.HasFlag(HotkeyModifiers.Control)) result |= NativeMethods.CarbonControlKey;
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) result |= NativeMethods.CarbonOptionKey;
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) result |= NativeMethods.CarbonShiftKey;
        if (modifiers.HasFlag(HotkeyModifiers.Windows)) result |= NativeMethods.CarbonCommandKey;
        return result;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        if (_handlerReference != 0)
        {
            NativeMethods.RemoveEventHandler(_handlerReference);
            _handlerReference = 0;
        }
    }

    private bool TryRegisterSet(
        IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys,
        out string errorMessage)
    {
        foreach (var pair in hotkeys)
        {
            if (!TryGetKeyCode(pair.Value.Key, out var keyCode))
            {
                errorMessage = $"{pair.Value.Key} is not a supported macOS shortcut key.";
                return false;
            }

            var identifier = new NativeMethods.EventHotKeyId
            {
                Signature = SilentTyperSignature,
                Id = (uint)pair.Key
            };
            var result = NativeMethods.RegisterEventHotKey(
                keyCode,
                ToCarbonModifiers(pair.Value.Modifiers),
                identifier,
                NativeMethods.GetApplicationEventTarget(),
                0,
                out var registration);
            if (result != 0 || registration == 0)
            {
                errorMessage = $"macOS could not register {pair.Value}. Another application may already use it (OSStatus {result}).";
                return false;
            }

            _registrations[pair.Key] = registration;
        }

        errorMessage = string.Empty;
        return true;
    }

    private int HandleEvent(nint nextHandler, nint eventReference, nint userData)
    {
        var result = NativeMethods.GetEventParameter(
            eventReference,
            EventParamDirectObject,
            TypeEventHotKeyId,
            0,
            8,
            0,
            out var identifier);
        if (result == 0 && identifier.Signature == SilentTyperSignature &&
            Enum.IsDefined((HotkeyCommand)identifier.Id))
        {
            var command = (HotkeyCommand)identifier.Id;
            CommandPressed?.Invoke(this, command);
            return 0;
        }

        return result;
    }

    private void UnregisterAll()
    {
        foreach (var registration in _registrations.Values)
        {
            NativeMethods.UnregisterEventHotKey(registration);
        }

        _registrations.Clear();
    }

    private static uint FourCc(string value)
    {
        if (value.Length != 4) throw new ArgumentException("A four-character code must contain four characters.", nameof(value));
        return ((uint)value[0] << 24) | ((uint)value[1] << 16) | ((uint)value[2] << 8) | value[3];
    }
}
