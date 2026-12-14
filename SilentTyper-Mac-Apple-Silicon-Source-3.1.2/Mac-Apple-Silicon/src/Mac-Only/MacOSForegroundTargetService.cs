using System.Diagnostics;
using System.Globalization;
using System.Text;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSForegroundTargetService : IForegroundTargetService
{
    private static readonly TimeSpan FocusChangeConfirmationDelay = TimeSpan.FromMilliseconds(120);
    private static readonly nint OwnerPidKey = CreateKey("kCGWindowOwnerPID");
    private static readonly nint WindowNumberKey = CreateKey("kCGWindowNumber");
    private static readonly nint WindowLayerKey = CreateKey("kCGWindowLayer");
    private static readonly nint OwnerNameKey = CreateKey("kCGWindowOwnerName");
    private static readonly nint WindowNameKey = CreateKey("kCGWindowName");
    private readonly int _currentProcessId = Environment.ProcessId;

    private static readonly TimeSpan WindowRecheckInterval = TimeSpan.FromMilliseconds(250);
    private NativeMethods.WindowRef? _focusedWindow;
    private long _lastWindowCheck;
    private bool _lastWindowMatched;

    public TargetDescriptor CaptureCurrentTarget()
    {
        // The active app comes from NSWorkspace (what actually receives keys);
        // the window list is only used to remember which of its windows.
        var processId = NativeMethods.GetFrontmostProcessId();
        var window = processId > 0 ? GetFrontmostWindow(processId) : GetFrontmostWindow(null);
        if (processId <= 0) processId = window?.ProcessId ?? 0;
        if (processId <= 0)
        {
            throw new InvalidOperationException("No application is focused. Click your destination text field first.");
        }

        if (processId == _currentProcessId)
        {
            throw new InvalidOperationException("Click the app you want to type into (not SilentTyper) before typing starts.");
        }

        string processName;
        try
        {
            using var process = Process.GetProcessById(processId);
            processName = process.ProcessName;
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("The focused application closed before typing could start.");
        }

        if (string.IsNullOrWhiteSpace(processName)) processName = window?.OwnerName ?? "the focused app";
        var displayName = string.IsNullOrWhiteSpace(window?.Title)
            ? processName
            : $"{processName} — {window!.Title}";
        _focusedWindow?.Dispose();
        _focusedWindow = NativeMethods.FocusedWindow(processId);
        _lastWindowCheck = 0;
        return new TargetDescriptor(
            ToId(window?.WindowNumber ?? 0, processId),
            processId,
            processName,
            displayName);
    }

    public bool IsCurrent(TargetDescriptor target)
    {
        if (!TryParseId(target.Id, out var expectedWindow, out var expectedProcessId))
        {
            return false;
        }

        var confirmation = Stopwatch.StartNew();
        do
        {
            if (NativeMethods.GetFrontmostProcessId() == expectedProcessId &&
                WindowStillFront(expectedWindow, expectedProcessId))
            {
                return true;
            }

            // A brief confirmation avoids pausing on a momentary focus blip.
            if (confirmation.Elapsed >= FocusChangeConfirmationDelay)
            {
                return false;
            }

            _lastWindowCheck = 0;
            Thread.Sleep(10);
        } while (true);
    }

    public bool StillExists(TargetDescriptor target) =>
        TryParseId(target.Id, out _, out var processId) && NativeMethods.ProcessExists(processId);

    // The window list is comparatively slow, so it is consulted at most a few
    // times per second; the process check above runs on every keystroke.
    private bool WindowStillFront(uint expectedWindow, int processId)
    {
        if (expectedWindow == 0 && _focusedWindow is null) return true;
        var now = Environment.TickCount64;
        if (_lastWindowCheck != 0 && now - _lastWindowCheck < WindowRecheckInterval.TotalMilliseconds)
        {
            return _lastWindowMatched;
        }

        // Spelling suggestions and floating panels can lead the CG list without
        // taking keyboard focus. Prefer the actual AX window when available.
        if (_focusedWindow is { } original)
        {
            using var current = NativeMethods.FocusedWindow(processId);
            _lastWindowMatched = current is not null && NativeMethods.CFEqual(original, current);
        }
        else
        {
            var window = GetFrontmostWindow(processId);
            _lastWindowMatched = window is not null && window.WindowNumber == expectedWindow;
        }
        _lastWindowCheck = now;
        return _lastWindowMatched;
    }

    private static WindowInfo? GetFrontmostWindow(int? processFilter)
    {
        var info = NativeMethods.CGWindowListCopyWindowInfo(
            NativeMethods.CgWindowListOptionOnScreenOnly | NativeMethods.CgWindowListExcludeDesktopElements,
            NativeMethods.CgNullWindowId);
        if (info == 0) return null;
        try
        {
            var count = NativeMethods.CFArrayGetCount(info);
            for (nint index = 0; index < count; index++)
            {
                var dictionary = NativeMethods.CFArrayGetValueAtIndex(info, index);
                if (!TryGetInt(dictionary, WindowLayerKey, out var layer) || layer != 0 ||
                    !TryGetInt(dictionary, OwnerPidKey, out var processId) || processId <= 0 ||
                    (processFilter is { } wanted && processId != wanted) ||
                    !TryGetInt(dictionary, WindowNumberKey, out var windowNumber) || windowNumber <= 0)
                {
                    continue;
                }

                return new WindowInfo(
                    (uint)windowNumber,
                    processId,
                    GetString(dictionary, OwnerNameKey),
                    GetString(dictionary, WindowNameKey));
            }

            return null;
        }
        finally
        {
            NativeMethods.CFRelease(info);
        }
    }

    private static bool TryGetInt(nint dictionary, nint key, out int value)
    {
        value = 0;
        var number = NativeMethods.CFDictionaryGetValue(dictionary, key);
        return number != 0 && NativeMethods.CFNumberGetValue(number, NativeMethods.CfNumberSInt32Type, out value);
    }

    private static string GetString(nint dictionary, nint key)
    {
        var value = NativeMethods.CFDictionaryGetValue(dictionary, key);
        if (value == 0) return string.Empty;
        var length = NativeMethods.CFStringGetLength(value);
        var byteCount = NativeMethods.CFStringGetMaximumSizeForEncoding(length, NativeMethods.CfStringEncodingUtf8) + 1;
        if (byteCount <= 1 || byteCount > int.MaxValue) return string.Empty;
        var buffer = new byte[(int)byteCount];
        if (!NativeMethods.CFStringGetCString(value, buffer, byteCount, NativeMethods.CfStringEncodingUtf8))
        {
            return string.Empty;
        }

        var terminator = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, terminator < 0 ? buffer.Length : terminator);
    }

    private static nint CreateKey(string value) =>
        NativeMethods.CFStringCreateWithCString(0, value, NativeMethods.CfStringEncodingUtf8);

    private static string ToId(uint windowNumber, int processId) =>
        $"{windowNumber.ToString(CultureInfo.InvariantCulture)}:{processId.ToString(CultureInfo.InvariantCulture)}";

    private static bool TryParseId(string id, out uint windowNumber, out int processId)
    {
        windowNumber = 0;
        processId = 0;
        var pieces = id.Split(':');
        return pieces.Length == 2 &&
               uint.TryParse(pieces[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out windowNumber) &&
               int.TryParse(pieces[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out processId) &&
               processId > 0;
    }

    private sealed record WindowInfo(uint WindowNumber, int ProcessId, string OwnerName, string Title);
}
