using System.Diagnostics;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSInputInjector : IInputInjector
{
    internal const long EventMarker = 0x53494C454E545459;
    private const int DefaultHoldMilliseconds = 60;
    private const int PermissionCheckInterval = 40;
    // Both sides of Command, Shift, Option and Control. Synthetic Shift flags on
    // printable characters must never be mistaken for a held physical key.
    private static readonly ushort[] ModifierKeys = [54, 55, 56, 60, 58, 61, 59, 62];
    private int _actionsSincePermissionCheck;

    private readonly Action<uint, nint> _post;
    public MacOSInputInjector() : this(NativeMethods.CGEventPost) { }
    private readonly Func<bool> _modifierDown;
    internal MacOSInputInjector(Action<uint, nint> post, Func<bool>? modifierDown = null)
    {
        _post = post;
        _modifierDown = modifierDown ?? AnyModifierIsDown;
    }

    public static bool CheckEventCreation()
    {
        // Capture the native down/up pair locally. Never post a diagnostic key.
        var count = 0;
        var probe = new MacOSInputInjector((_, e) =>
        {
            if (NativeMethods.CGEventGetIntegerValueField(e, NativeMethods.CgEventSourceUserData) == EventMarker)
                count++;
        });
        return probe.PostText("A", 1).Success && count == 2;
    }

    public InjectionResult PrepareForSession()
    {
        if (!MacOSPermissionService.IsTrusted())
        {
            MacOSPermissionService.Prompt();
            return InjectionResult.Failed(
                1,
                "SilentTyper needs Accessibility permission. Click \"Open Accessibility\" at the top of SilentTyper, switch SilentTyper on, then try again.");
        }

        if (!WaitForModifierRelease())
        {
            return InjectionResult.Failed(0, "Release Control, Option, Shift, and Command before typing starts.");
        }

        _actionsSincePermissionCheck = 0;
        return InjectionResult.Ok;
    }

    public InjectionResult Inject(InputAction action)
    {
        if (_modifierDown())
        {
            return InjectionResult.Failed(0, "Release Control, Option, Shift, and Command before typing resumes.");
        }

        // Checking permission on every key is wasted work; a periodic check
        // still catches the user switching SilentTyper off mid-run.
        if (++_actionsSincePermissionCheck >= PermissionCheckInterval)
        {
            _actionsSincePermissionCheck = 0;
            if (!MacOSPermissionService.IsTrusted())
            {
                return InjectionResult.Failed(
                    1,
                    "macOS turned off SilentTyper's Accessibility permission. Turn it back on in System Settings, then resume.");
            }
        }

        var hold = action.HoldMilliseconds > 0 ? action.HoldMilliseconds : DefaultHoldMilliseconds;
        return action.Kind switch
        {
            InputActionKind.UnicodeText => PostText(action.Text ?? string.Empty, hold),
            InputActionKind.Enter => PostKey(36, 0, null, hold),
            InputActionKind.Tab => PostKey(48, 0, null, hold),
            InputActionKind.Backspace => PostKey(51, 0, null, hold),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    private InjectionResult PostText(string text, int hold)
    {
        if (text.Length == 0)
        {
            return InjectionResult.Failed(0, "Unicode input text cannot be empty.");
        }

        // Use the real key position when the character has one on a US
        // keyboard, so apps see a normal key press. The Unicode string is
        // still attached, so the typed character is always exactly right.
        ushort keyCode = 0;
        ulong flags = 0;
        if (text.Length == 1 && MacKeyMap.TryGet(text[0], out var mapped, out var shifted))
        {
            keyCode = mapped;
            if (shifted) flags = NativeMethods.CgEventFlagMaskShift;
        }

        return PostKey(keyCode, flags, text.ToCharArray(), hold);
    }

    private InjectionResult PostKey(ushort keyCode, ulong flags, char[]? characters, int hold)
    {
        var keyDown = CreateMarkedKeyboardEvent(keyCode, true);
        var keyUp = CreateMarkedKeyboardEvent(keyCode, false);
        if (keyDown == 0 || keyUp == 0)
        {
            Release(keyDown);
            Release(keyUp);
            return InjectionResult.Failed(0, "macOS could not create a keyboard event.");
        }

        try
        {
            if (characters is not null)
            {
                NativeMethods.CGEventKeyboardSetUnicodeString(keyDown, (nuint)characters.Length, characters);
                NativeMethods.CGEventKeyboardSetUnicodeString(keyUp, (nuint)characters.Length, characters);
            }

            NativeMethods.CGEventSetFlags(keyDown, flags);
            NativeMethods.CGEventSetFlags(keyUp, 0);
            _post(NativeMethods.CgEventTapHid, keyDown);
            Thread.Sleep(hold);
            _post(NativeMethods.CgEventTapHid, keyUp);
            return InjectionResult.Ok;
        }
        finally
        {
            NativeMethods.CFRelease(keyDown);
            NativeMethods.CFRelease(keyUp);
        }
    }

    private static nint CreateMarkedKeyboardEvent(ushort keyCode, bool keyDown)
    {
        var eventReference = NativeMethods.CGEventCreateKeyboardEvent(0, keyCode, keyDown);
        if (eventReference != 0)
        {
            NativeMethods.CGEventSetIntegerValueField(
                eventReference,
                NativeMethods.CgEventSourceUserData,
                EventMarker);
        }

        return eventReference;
    }

    private static bool WaitForModifierRelease()
    {
        if (!AnyModifierIsDown()) return true;
        var releaseWait = Stopwatch.StartNew();
        while (AnyModifierIsDown())
        {
            if (releaseWait.Elapsed >= TimeSpan.FromSeconds(2)) return false;
            Thread.Sleep(5);
        }

        return true;
    }

    private static bool AnyModifierIsDown() =>
        ModifierKeys.Any(key => NativeMethods.CGEventSourceKeyState(NativeMethods.CgEventSourceStateHidSystemState, key));

    private static void Release(nint value)
    {
        if (value != 0) NativeMethods.CFRelease(value);
    }
}

// US ANSI virtual key codes for printable ASCII.
internal static class MacKeyMap
{
    private static readonly Dictionary<char, (ushort Code, bool Shift)> Map = Build();

    public static bool TryGet(char value, out ushort keyCode, out bool shift)
    {
        if (Map.TryGetValue(value, out var entry))
        {
            keyCode = entry.Code;
            shift = entry.Shift;
            return true;
        }

        keyCode = 0;
        shift = false;
        return false;
    }

    private static Dictionary<char, (ushort, bool)> Build()
    {
        var map = new Dictionary<char, (ushort, bool)>();
        void Add(char plain, char shifted, ushort code)
        {
            map[plain] = (code, false);
            map[shifted] = (code, true);
        }

        ushort[] letterCodes = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6];
        for (var index = 0; index < 26; index++)
        {
            Add((char)('a' + index), (char)('A' + index), letterCodes[index]);
        }

        Add('1', '!', 18); Add('2', '@', 19); Add('3', '#', 20); Add('4', '$', 21); Add('5', '%', 23);
        Add('6', '^', 22); Add('7', '&', 26); Add('8', '*', 28); Add('9', '(', 25); Add('0', ')', 29);
        Add('-', '_', 27); Add('=', '+', 24); Add('[', '{', 33); Add(']', '}', 30); Add('\\', '|', 42);
        Add(';', ':', 41); Add('\'', '"', 39); Add(',', '<', 43); Add('.', '>', 47); Add('/', '?', 44);
        Add('`', '~', 50);
        map[' '] = (49, false);
        return map;
    }
}
