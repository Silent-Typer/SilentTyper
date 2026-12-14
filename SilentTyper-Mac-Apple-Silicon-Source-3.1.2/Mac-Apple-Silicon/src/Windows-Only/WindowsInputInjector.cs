using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows;

public sealed class WindowsInputInjector : IInputInjector, IDisposable
{
    private const int DefaultHoldMilliseconds = 60;
    private nint _highResolutionTimer = CreateHighResolutionTimer();
    private bool _disposed;

    ~WindowsInputInjector()
    {
        ReleaseTimer();
    }

    public InjectionResult PrepareForSession()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!WaitForModifierRelease())
        {
            return InjectionResult.Failed(0, "Release Ctrl, Alt, Shift, and Windows keys before typing starts.");
        }

        PreciseDelay(80);
        return InjectionResult.Ok;
    }

    public InjectionResult Inject(InputAction action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!WaitForModifierRelease())
        {
            return InjectionResult.Failed(0, "Release Ctrl, Alt, Shift, and Windows keys before typing resumes.");
        }

        var hold = action.HoldMilliseconds > 0 ? action.HoldMilliseconds : DefaultHoldMilliseconds;
        var inputs = BuildInputs(action);

        // Shifted printable key: Shift down, a short lead, key down, hold,
        // key up, Shift up - the same order a person's hands produce.
        if (inputs.Length == 4 && inputs[0].Union.Keyboard.VirtualKey == 0x10)
        {
            var lead = Math.Clamp(hold / 3, 6, 35);
            return Send(inputs[0]) ?? Wait(lead) ?? Send(inputs[1]) ?? Wait(hold) ??
                   Send(inputs[2]) ?? Wait(Math.Clamp(hold / 5, 4, 20)) ?? Send(inputs[3]) ?? InjectionResult.Ok;
        }

        // One key (or one UTF-16 surrogate pair): press, hold, release.
        // Anything longer (combining marks, emoji sequences) goes as one packet.
        var half = inputs.Length / 2;
        if (inputs.Length is 2 or 4)
        {
            var down = inputs[..half];
            var up = inputs[half..];
            if ((inputs[0].Union.Keyboard.Flags & NativeMethods.KeyEventUnicode) != 0 && inputs.Length == 4)
            {
                // Surrogate pair layout is [high down, low down, high up, low up].
                down = [inputs[0], inputs[1]];
                up = [inputs[2], inputs[3]];
            }

            return SendBatch(down) ?? Wait(hold) ?? SendBatch(up) ?? InjectionResult.Ok;
        }

        return SendBatch(inputs) ?? Wait(Math.Min(hold, 40)) ?? InjectionResult.Ok;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseTimer();
        GC.SuppressFinalize(this);
    }

    private void ReleaseTimer()
    {
        var timer = Interlocked.Exchange(ref _highResolutionTimer, 0);
        if (timer != 0) NativeMethods.CloseHandle(timer);
    }

    // Each helper returns null on success so calls chain with ??.
    private static InjectionResult? Send(NativeMethods.Input input) => SendBatch([input]);

    private static InjectionResult? SendBatch(NativeMethods.Input[] inputs)
    {
        var inserted = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
        return inserted == inputs.Length ? null : BuildFailure((uint)inputs.Length, inserted);
    }

    private InjectionResult? Wait(int milliseconds)
    {
        PreciseDelay(milliseconds);
        return null;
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

    private void PreciseDelay(int milliseconds)
    {
        if (_highResolutionTimer != 0)
        {
            var dueTime = -milliseconds * 10_000L;
            if (NativeMethods.SetWaitableTimerEx(_highResolutionTimer, in dueTime, 0, 0, 0, 0, 0) &&
                NativeMethods.WaitForSingleObject(_highResolutionTimer, uint.MaxValue) == NativeMethods.WaitObject0)
            {
                return;
            }
        }

        var delay = Stopwatch.StartNew();
        if (milliseconds > 16) Thread.Sleep(milliseconds - 15);
        while (delay.ElapsedMilliseconds < milliseconds) Thread.SpinWait(64);
    }

    private static nint CreateHighResolutionTimer()
    {
        var access = NativeMethods.Synchronize | NativeMethods.TimerModifyState;
        var timer = NativeMethods.CreateWaitableTimerEx(0, null, NativeMethods.CreateWaitableTimerHighResolution, access);
        return timer != 0 ? timer : NativeMethods.CreateWaitableTimerEx(0, null, 0, access);
    }

    private static InjectionResult BuildFailure(uint expected, uint inserted)
    {
        var error = Marshal.GetLastPInvokeError();
        var detail = error is 0 or 5 ? "Windows blocked typing. Reopen the destination without Run as administrator and select a normal text field." : new Win32Exception(error).Message;
        return InjectionResult.Failed(error, $"Windows accepted {inserted} of {expected} input events. {detail}");
    }

    private static bool AnyModifierIsDown() =>
        IsDown(0x10) || IsDown(0x11) || IsDown(0x12) || IsDown(0x5B) || IsDown(0x5C);

    private static bool IsDown(int virtualKey) =>
        (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    internal static NativeMethods.Input[] BuildInputs(InputAction action)
    {
        return action.Kind switch
        {
            InputActionKind.UnicodeText => BuildUnicodeInputs(action.Text ?? string.Empty),
            InputActionKind.Enter => BuildVirtualKeyInputs(0x0D),
            InputActionKind.Tab => BuildVirtualKeyInputs(0x09),
            InputActionKind.Backspace => BuildVirtualKeyInputs(0x08),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    private static NativeMethods.Input[] BuildUnicodeInputs(string text)
    {
        if (text.Length == 0)
        {
            throw new ArgumentException("Unicode input text cannot be empty.", nameof(text));
        }

        if (TryBuildPrintableAsciiInputs(text, out var printableInputs))
        {
            return printableInputs;
        }

        if (text.Length > 1 && text.All(value => value == text[0]) &&
            TryBuildPrintableAsciiInputs(text[..1], out var repeatedUnit))
        {
            var repeatedInputs = new NativeMethods.Input[repeatedUnit.Length * text.Length];
            for (var index = 0; index < text.Length; index++)
            {
                repeatedUnit.CopyTo(repeatedInputs, index * repeatedUnit.Length);
            }

            return repeatedInputs;
        }

        return BuildUnicodePacketInputs(text);
    }

    private static NativeMethods.Input[] BuildUnicodePacketInputs(string text)
    {
        var inputs = new List<NativeMethods.Input>(text.Length * 2);
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                var high = text[index];
                var low = text[++index];
                inputs.Add(CreateKeyboardInput(0, high, NativeMethods.KeyEventUnicode));
                inputs.Add(CreateKeyboardInput(0, low, NativeMethods.KeyEventUnicode));
                inputs.Add(CreateKeyboardInput(0, high, NativeMethods.KeyEventUnicode | NativeMethods.KeyEventKeyUp));
                inputs.Add(CreateKeyboardInput(0, low, NativeMethods.KeyEventUnicode | NativeMethods.KeyEventKeyUp));
                continue;
            }

            inputs.Add(CreateKeyboardInput(0, text[index], NativeMethods.KeyEventUnicode));
            inputs.Add(CreateKeyboardInput(0, text[index], NativeMethods.KeyEventUnicode | NativeMethods.KeyEventKeyUp));
        }

        return inputs.ToArray();
    }

    private static bool TryBuildPrintableAsciiInputs(string text, out NativeMethods.Input[] inputs)
    {
        inputs = [];
        if (text.Length != 1 || text[0] is < ' ' or > '~')
        {
            return false;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        var targetThreadId = foreground == 0 ? 0 : NativeMethods.GetWindowThreadProcessId(foreground, out _);
        var keyboardLayout = NativeMethods.GetKeyboardLayout(targetThreadId);
        var mapping = NativeMethods.VkKeyScanEx(text[0], keyboardLayout);
        if (mapping == -1)
        {
            return false;
        }

        var virtualKey = (ushort)(mapping & 0xFF);
        var modifierState = (mapping >> 8) & 0xFF;
        if ((modifierState & ~1) != 0)
        {
            // Avoid Ctrl/Alt/AltGr mappings; Unicode packets are safer for those.
            return false;
        }

        var needsShift = (modifierState & 1) != 0;
        if (char.IsAsciiLetter(text[0]) && (NativeMethods.GetKeyState(NativeMethods.VkCapital) & 1) != 0)
        {
            needsShift = !needsShift;
        }

        var scanMapping = NativeMethods.MapVirtualKeyEx(virtualKey, 4, keyboardLayout);
        if (scanMapping == 0)
        {
            return false;
        }

        var scanCode = (ushort)(scanMapping & 0xFF);
        var scanFlags = NativeMethods.KeyEventScanCode;
        if ((scanMapping & 0xFF00) is 0xE000 or 0xE100)
        {
            scanFlags |= NativeMethods.KeyEventExtendedKey;
        }

        if (!needsShift)
        {
            inputs = BuildScanCodeInputs(scanCode, scanFlags);
            return true;
        }

        inputs =
        [
            CreateKeyboardInput(0x10, 0, 0),
            CreateKeyboardInput(0, scanCode, scanFlags),
            CreateKeyboardInput(0, scanCode, scanFlags | NativeMethods.KeyEventKeyUp),
            CreateKeyboardInput(0x10, 0, NativeMethods.KeyEventKeyUp)
        ];
        return true;
    }

    private static NativeMethods.Input[] BuildScanCodeInputs(ushort scanCode, uint flags) =>
    [
        CreateKeyboardInput(0, scanCode, flags),
        CreateKeyboardInput(0, scanCode, flags | NativeMethods.KeyEventKeyUp)
    ];

    private static NativeMethods.Input[] BuildVirtualKeyInputs(ushort virtualKey) =>
    [
        CreateKeyboardInput(virtualKey, 0, 0),
        CreateKeyboardInput(virtualKey, 0, NativeMethods.KeyEventKeyUp)
    ];

    private static NativeMethods.Input CreateKeyboardInput(ushort virtualKey, ushort scanCode, uint flags) =>
        new()
        {
            Type = NativeMethods.InputKeyboard,
            Union = new NativeMethods.InputUnion
            {
                Keyboard = new NativeMethods.KeyboardInput
                {
                    VirtualKey = virtualKey,
                    ScanCode = scanCode,
                    Flags = flags,
                    ExtraInfo = NativeMethods.MessageExtraInfoMarker
                }
            }
        };
}
