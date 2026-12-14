using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SilentTyper.Core;
using SilentTyper.Platform.Windows;

if (args.Length is < 1 or > 2 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Pass the built SilentTyper.TargetHarness.exe path.");
    return 2;
}

var mode = args.Length == 2 ? args[1] : "--hotkey";
var supportedModes = new[] { "--hotkey", "--direct", "--raw", "--batchduplicate", "--250", "--duplicate", "--long100", "--long250", "--human", "--special" };
if (!supportedModes.Contains(mode, StringComparer.Ordinal))
{
    Console.Error.WriteLine($"Unknown mode '{mode}'. Supported modes: {string.Join(", ", supportedModes)}.");
    return 2;
}

var directStart = string.Equals(mode, "--direct", StringComparison.Ordinal);
var rawStart = mode is "--raw" or "--batchduplicate";
var longRun = mode is "--long100" or "--long250";
var humanLike = string.Equals(mode, "--human", StringComparison.Ordinal);
var expected = mode switch
{
    "--special" => "Literal tab:\tkept in one editor. Caf\u00e9 \U0001F642.\nSecond line.",
    "--human" => "Human-like typing corrects believable mistakes and still leaves this exact final text.",
    "--duplicate" or "--batchduplicate" => "passage address success assessment",
    "--long100" or "--long250" => string.Concat(Enumerable.Repeat(
        "Reliable global typing preserves every character, punctuation mark, and space. ", 4)) +
        "The final sentence verifies a passage longer than two hundred text elements.",
    _ => "Exact global hotkey typing: Caf\u00e9 \U0001F642.\nSecond line."
};
var sessionTestWpm = mode is "--250" or "--duplicate" or "--long250" ? 250 : 100;
var timingMode = humanLike ? TimingMode.HumanLike : TimingMode.Constant;
var expectedTextElements = TextScheduleBuilder.ParseTextElements(expected).Count;
var expectedDuration = TimeSpan.FromSeconds(expectedTextElements * 12d / sessionTestWpm);
var resultPath = Path.Combine(Path.GetTempPath(), $"SilentTyper-e2e-{Guid.NewGuid():N}.txt");
Process? targetProcess = null;

try
{
    var startInfo = new ProcessStartInfo(args[0])
    {
        UseShellExecute = false
    };
    startInfo.Environment["SILENTTYPER_E2E_OUTPUT"] = resultPath;
    targetProcess = Process.Start(startInfo) ?? throw new InvalidOperationException("The integration target did not start.");
    targetProcess.WaitForInputIdle(5_000);

    var windowDeadline = Stopwatch.StartNew();
    while ((targetProcess.MainWindowHandle == 0 ||
            !string.Equals(targetProcess.MainWindowTitle, "SilentTyper Integration Target", StringComparison.Ordinal)) &&
           windowDeadline.Elapsed < TimeSpan.FromSeconds(5))
    {
        Thread.Sleep(25);
        targetProcess.Refresh();
    }

    if (targetProcess.MainWindowHandle == 0 ||
        !string.Equals(targetProcess.MainWindowTitle, "SilentTyper Integration Target", StringComparison.Ordinal))
    {
        throw new InvalidOperationException("The integration target did not create a window.");
    }

    var targetWindow = targetProcess.MainWindowHandle;
    var editorHostWindow = targetWindow;

    var hotkeys = new Dictionary<HotkeyCommand, HotkeyGesture>
    {
        [HotkeyCommand.StartOrResume] = HotkeyGesture.StartDefault,
        [HotkeyCommand.Resume] = HotkeyGesture.ResumeDefault,
        [HotkeyCommand.Pause] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, "F10"),
        [HotkeyCommand.EmergencyStop] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, "F12")
    };
    // Codex's desktop controller injects focus clicks while visible QA windows are
    // open. Keyboard protection remains active here; the shipped app uses the default
    // keyboard-and-mouse guard.
    var physicalInputGuard = new WindowsPhysicalInputGuard(hotkeys, monitorMouse: false);
    using var controller = new TypingSessionController(
        new TextScheduleBuilder(),
        new WindowsInputInjector(),
        new WindowsForegroundTargetService(),
        physicalInputGuard,
        new WindowsSystemSessionMonitor(),
        new WindowsStatusCueService { Enabled = false });
    using var hotkeyService = new WindowsGlobalHotkeyService();
    if (!hotkeyService.Register(hotkeys, out var registrationError))
    {
        throw new InvalidOperationException(registrationError);
    }

    using var startHandled = new ManualResetEventSlim();
    using var terminalStateReached = new ManualResetEventSlim();
    SessionCommandResult? startResult = null;
    SessionSnapshot? terminalSnapshot = null;
    hotkeyService.CommandPressed += (_, command) =>
    {
        if (command != HotkeyCommand.StartOrResume) return;
        if (E2eNative.GetForegroundWindow() != targetWindow)
            throw new InvalidOperationException("Test target is no longer focused.");
        startResult = controller.StartOrResume(expected, new TypingOptions(sessionTestWpm, timingMode, 2));
        startHandled.Set();
    };
    controller.SnapshotChanged += (_, snapshot) =>
    {
        if (snapshot.State is TypingSessionState.Completed or TypingSessionState.Paused or TypingSessionState.Faulted or TypingSessionState.Stopped)
        {
            terminalSnapshot = snapshot;
            terminalStateReached.Set();
        }
    };

    // Never pull focus back from the person using the desktop.
    var settled = Stopwatch.StartNew();
    while (settled.Elapsed < TimeSpan.FromSeconds(1))
    {
        if (E2eNative.GetForegroundWindow() != targetWindow)
            throw new InvalidOperationException("Target lost focus before start. Session cancelled.");
        Thread.Sleep(25);
    }
    if (E2eNative.ReadEditorText(targetWindow).Length != 0)
        throw new InvalidOperationException("Test editor already has input. Session cancelled.");

    if (rawStart)
    {
        var rawTargets = new WindowsForegroundTargetService();
        var rawTarget = rawTargets.CaptureCurrentTarget();
        var rawInjector = new WindowsInputInjector();
        var preparation = rawInjector.PrepareForSession();
        if (!preparation.Success) throw new InvalidOperationException(preparation.Message);
        var rawElements = TextScheduleBuilder.ParseTextElements(expected);
        for (var rawIndex = 0; rawIndex < rawElements.Count; rawIndex++)
        {
            if (!rawTargets.IsCurrent(rawTarget)) throw new InvalidOperationException("Focus left the raw integration target.");
            var element = rawElements[rawIndex];
            if (mode == "--batchduplicate" && rawIndex + 1 < rawElements.Count && rawElements[rawIndex + 1] == element)
            {
                element += rawElements[++rawIndex];
            }
            var action = element switch
            {
                "\n" => InputAction.Enter,
                "\t" => InputAction.Tab,
                _ => InputAction.Unicode(element)
            };
            var result = rawInjector.Inject(action);
            if (!result.Success) throw new InvalidOperationException(result.Message);
            Thread.Sleep(48);
        }
    }
    else if (directStart)
    {
        if (E2eNative.GetForegroundWindow() != targetWindow)
            throw new InvalidOperationException("Test target is no longer focused.");
        startResult = controller.StartOrResume(expected, new TypingOptions(sessionTestWpm, timingMode, 2));
        startHandled.Set();
    }
    else
    {
        E2eNative.PressStartHotkey();
    }
    if (!rawStart && !startHandled.Wait(TimeSpan.FromSeconds(5)))
    {
        throw new InvalidOperationException("The registered global Start hotkey was not received.");
    }

    if (!rawStart && (startResult is null || !startResult.Success))
    {
        throw new InvalidOperationException(startResult?.Message ?? "The typing session did not start.");
    }

    var completionTimeout = expectedDuration + TimeSpan.FromSeconds(20);
    if (!rawStart && !terminalStateReached.Wait(completionTimeout))
    {
        throw new TimeoutException($"The typing session did not finish within {completionTimeout.TotalSeconds:F0} seconds.");
    }

    if (!rawStart && terminalSnapshot?.State != TypingSessionState.Completed)
    {
        var foreground = E2eNative.GetForegroundWindow();
        E2eNative.GetWindowThreadProcessId(foreground, out var foregroundProcessId);
        var foregroundProcess = foregroundProcessId == 0 ? "none" : Process.GetProcessById((int)foregroundProcessId).ProcessName;
        var handleEvents = File.Exists(resultPath + ".events") ? File.ReadAllText(resultPath + ".events").Replace(Environment.NewLine, " | ", StringComparison.Ordinal) : "none";
        throw new InvalidOperationException($"The typing session ended in {terminalSnapshot?.State} after {terminalSnapshot?.CompletedTextElements}/{terminalSnapshot?.TotalTextElements}: {terminalSnapshot?.StatusMessage}. Foreground={foregroundProcess} pid={foregroundProcessId} {E2eNative.DescribeWindow(foreground)} target={E2eNative.DescribeWindow(targetWindow)}. HandleEvents={handleEvents}");
    }

    var fileDeadline = Stopwatch.StartNew();
    string observed;
    do
    {
        observed = E2eNative.ReadEditorText(editorHostWindow);
        if (observed == expected.Replace("\n", Environment.NewLine, StringComparison.Ordinal)) break;
        Thread.Sleep(25);
    } while (fileDeadline.Elapsed < TimeSpan.FromSeconds(2));

    var normalizedObserved = observed.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    if (!string.Equals(normalizedObserved, expected, StringComparison.Ordinal))
    {
        var escapedObserved = normalizedObserved.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);
        var foreground = E2eNative.GetForegroundWindow();
        var handleEvents = File.Exists(resultPath + ".events") ? File.ReadAllText(resultPath + ".events").Replace(Environment.NewLine, " | ", StringComparison.Ordinal) : "none";
        throw new InvalidOperationException($"Exact-output check failed. Expected {expected.Length} UTF-16 units, observed {normalizedObserved.Length}: '{escapedObserved}'. Foreground={E2eNative.DescribeWindow(foreground)} target={E2eNative.DescribeWindow(targetWindow)}. HandleEvents={handleEvents}");
    }

    if (longRun && terminalSnapshot is not null)
    {
        var timingError = Math.Abs(terminalSnapshot.ActiveElapsed.TotalMilliseconds - expectedDuration.TotalMilliseconds) /
                          expectedDuration.TotalMilliseconds;
        if (timingError > 0.03)
        {
            throw new InvalidOperationException(
                $"Timing check failed. Expected {expectedDuration.TotalSeconds:F3}s, observed {terminalSnapshot.ActiveElapsed.TotalSeconds:F3}s ({timingError:P2} error)." );
        }
    }

    var modeLabel = rawStart ? "raw SendInput" : directStart ? "direct session" : "global hotkey session";
    var timingLabel = terminalSnapshot is null
        ? string.Empty
        : $" in {terminalSnapshot.ActiveElapsed.TotalSeconds:F3}s (target {expectedDuration.TotalSeconds:F3}s)";
    Console.WriteLine($"PASS: {modeLabel} produced exact output ({expectedTextElements} text elements){timingLabel}." );
    return 0;
}
finally
{
    if (targetProcess is not null && !targetProcess.HasExited)
    {
        targetProcess.CloseMainWindow();
        if (!targetProcess.WaitForExit(2_000)) targetProcess.Kill(true);
    }

    try
    {
        if (File.Exists(resultPath)) File.Delete(resultPath);
        if (File.Exists(resultPath + ".events")) File.Delete(resultPath + ".events");
    }
    catch (IOException)
    {
    }
}

internal static partial class E2eNative
{
    private const uint InputKeyboard = 1;
    private const uint KeyUp = 0x0002;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(nint window, [Out] char[] className, int maximumCount);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(nint window, [Out] char[] text, int maximumCount);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumChildWindows(nint parent, EnumWindowProcedure callback, nint parameter);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessageValue(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageText(nint window, uint message, nuint wParam, [Out] char[] lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
    private static partial uint SendInput(uint count, [In] Input[] inputs, int size);

    internal static void PressStartHotkey()
    {
        Input[] inputs =
        [
            Key(0x11, false),
            Key(0x12, false),
            Key(0x78, false),
            Key(0x78, true),
            Key(0x12, true),
            Key(0x11, true)
        ];
        var inserted = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (inserted != inputs.Length)
        {
            throw new InvalidOperationException($"The hotkey driver inserted {inserted} of {inputs.Length} events (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    internal static string DescribeWindow(nint window)
    {
        var className = new char[256];
        var title = new char[256];
        var classLength = GetClassName(window, className, className.Length);
        var titleLength = GetWindowText(window, title, title.Length);
        var owner = GetWindow(window, 4);
        return $"hwnd=0x{window.ToInt64():X} class='{new string(className, 0, Math.Max(classLength, 0))}' title='{new string(title, 0, Math.Max(titleLength, 0))}' owner=0x{owner.ToInt64():X}";
    }

    internal static string ReadEditorText(nint parent)
    {
        nint editor = 0;
        EnumChildWindows(parent, (window, _) =>
        {
            var className = new char[256];
            var classLength = GetClassName(window, className, className.Length);
            var value = new string(className, 0, Math.Max(classLength, 0));
            if (value.Contains("EDIT", StringComparison.OrdinalIgnoreCase))
            {
                editor = window;
                return false;
            }

            return true;
        }, 0);

        if (editor == 0) return string.Empty;
        var length = SendMessageValue(editor, 0x000E, 0, 0).ToInt32();
        if (length <= 0) return string.Empty;
        var text = new char[length + 1];
        var copied = SendMessageText(editor, 0x000D, (nuint)text.Length, text).ToInt32();
        return copied <= 0 ? string.Empty : new string(text, 0, copied);
    }

    private static Input Key(ushort virtualKey, bool keyUp) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion
        {
            Keyboard = new KeyboardInput
            {
                VirtualKey = virtualKey,
                Flags = keyUp ? KeyUp : 0
            }
        }
    };

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool EnumWindowProcedure(nint window, nint parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        internal uint Type;
        internal InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] internal KeyboardInput Keyboard;
        [FieldOffset(0)] internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort VirtualKey;
        internal ushort ScanCode;
        internal uint Flags;
        internal uint Time;
        internal nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X;
        internal int Y;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal nint ExtraInfo;
    }
}
