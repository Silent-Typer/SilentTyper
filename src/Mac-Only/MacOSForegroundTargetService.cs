using System.Diagnostics;
using System.Globalization;
using System.Text;
using SilentTyper.Core;

namespace SilentTyper.Platform.MacOS;

public sealed class MacOSForegroundTargetService : IForegroundTargetService, IDisposable
{
    private static readonly nint OwnerPidKey = CreateKey("kCGWindowOwnerPID");
    private static readonly nint WindowNumberKey = CreateKey("kCGWindowNumber");
    private static readonly nint WindowLayerKey = CreateKey("kCGWindowLayer");
    private static readonly nint OwnerNameKey = CreateKey("kCGWindowOwnerName");
    private static readonly nint WindowNameKey = CreateKey("kCGWindowName");
    private readonly int _currentProcessId = Environment.ProcessId;

    private NativeMethods.WindowRef? _focusedWindow, _field;
    private string? _pendingId;
    private string? _approvedWarning;
    public string? ExpectedWindow { get; set; }
    public bool ConfirmNext { get; set; }
    public void ForgetConfirmation() { _pendingId = null; ConfirmNext = false; }
    public bool CanConfirm => _pendingId != null;
    public void Dispose() => ReleaseTarget();
    private void ReleaseTarget()
    {
        _field?.Dispose();
        _focusedWindow?.Dispose();
        _focusedWindow = _field = null;
    }

    public TargetDescriptor? Peek()
    {
        var pid = NativeMethods.GetFrontmostProcessId();
        if (pid <= 0 || pid == _currentProcessId) return null;
        var window = GetFrontmostWindow(pid);
        if (window is null) return null;
        var name = window.OwnerName;
        return new(ToId(window.WindowNumber, pid), pid, name,
            string.IsNullOrEmpty(window.Title) ? name : $"{name} — {window.Title}");
    }

    private static string? Warning(NativeMethods.WindowRef? field)
    {
        if (field is null) return "Cannot verify the focused field.";
        var role = NativeMethods.FieldAttribute(field, "AXRole");
        var subrole = NativeMethods.FieldAttribute(field, "AXSubrole");
        return Classify(role, subrole, role != "AXSecureTextField" && subrole != "AXSecureTextField" &&
            NativeMethods.FieldAttribute(field, "AXSelectedTextRange", true) == "selected");
    }

    internal static string? Classify(string? role, string? subrole, bool selected)
    {
        if (subrole == "AXSecureTextField" || role == "AXSecureTextField")
            throw new InvalidOperationException("Typing blocked in a secure field.");
        if (selected)
            return "Typing may replace selected text.";
        return role is "AXTextField" or "AXTextArea" or "AXComboBox" ? null : "Cannot verify an editable field.";
    }

    public TargetDescriptor CaptureCurrentTarget()
    {
        // The active app comes from NSWorkspace (what actually receives keys);
        // the window list is only used to remember which of its windows.
        var expected = ExpectedWindow;
        ExpectedWindow = null;
        var requested = ConfirmNext;
        ConfirmNext = false;
        var processId = NativeMethods.GetFrontmostProcessId();
        var window = processId > 0 ? GetFrontmostWindow(processId) : null;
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
        var id = ToId(window?.WindowNumber ?? 0, processId);
        if (expected != null && expected != id)
            throw new InvalidOperationException("Destination changed before typing. Start again.");
        var confirm = requested && id == _pendingId;
        _pendingId = null;
        var focused = NativeMethods.FocusedWindow(processId);
        var field = NativeMethods.FocusedWindow(processId, "AXFocusedUIElement");
        var matched = confirm && Same(_field, field) && Same(_focusedWindow, focused);
        ReleaseTarget();
        _focusedWindow = focused;
        _field = field;
        if (window is null && focused is null)
            throw new InvalidOperationException("Cannot identify the destination window.");
        var issue = Warning(field);
        var approved = matched && issue == _approvedWarning;
        _approvedWarning = issue;
        if (issue is { } warning && !approved)
        {
            _pendingId = id;
            throw new InvalidOperationException($"{processName} · {warning} Check the field before confirming.");
        }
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

        if (NativeMethods.GetFrontmostProcessId() != expectedProcessId) return false;
        if (!MacOSPermissionService.IsTrusted())
            throw new InvalidOperationException("Accessibility or keyboard posting permission was lost.");
        if (_focusedWindow is not null)
        {
            using var current = NativeMethods.FocusedWindow(expectedProcessId);
            if (!Same(_focusedWindow, current)) return false;
        }
        else if (GetFrontmostWindow(expectedProcessId)?.WindowNumber != expectedWindow) return false;
        using var field = NativeMethods.FocusedWindow(expectedProcessId, "AXFocusedUIElement");
        if (!Same(_field, field)) return false;
        if (Warning(field) is { } issue && issue != _approvedWarning) return false;
        return NativeMethods.GetFrontmostProcessId() == expectedProcessId;
    }

    private static bool Same(NativeMethods.WindowRef? original, NativeMethods.WindowRef? current) =>
        original is null ? current is null : current is not null && NativeMethods.CFEqual(original, current);

    public bool StillExists(TargetDescriptor target) =>
        TryParseId(target.Id, out _, out var processId) && NativeMethods.ProcessExists(processId);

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
