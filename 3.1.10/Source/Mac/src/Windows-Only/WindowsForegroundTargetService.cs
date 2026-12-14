using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows;

public sealed class WindowsForegroundTargetService : IForegroundTargetService
{
    private static readonly TimeSpan FocusChangeConfirmationDelay = TimeSpan.FromMilliseconds(120);
    private readonly int _currentProcessId = Environment.ProcessId;
    private readonly int _currentIntegrityLevel;

    public WindowsForegroundTargetService()
    {
        _currentIntegrityLevel = TryGetIntegrityLevel((uint)_currentProcessId, out var level) ? level : 0x2000;
    }

    public TargetDescriptor CaptureCurrentTarget()
    {
        var window = GetRootForegroundWindow();
        if (window == 0 || !NativeMethods.IsWindow(window))
        {
            throw new InvalidOperationException("No valid target window is focused.");
        }

        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        if (processId == _currentProcessId)
        {
            throw new InvalidOperationException("Focus another application before pressing Start.");
        }

        if (!TryGetIntegrityLevel(processId, out var targetIntegrity))
        {
            throw new InvalidOperationException("Windows could not verify access. Reopen the destination without Run as administrator, then try again in a normal text field.");
        }

        if (targetIntegrity > _currentIntegrityLevel)
        {
            throw new InvalidOperationException("The focused application is elevated. Close it and reopen it without Run as administrator, then start again.");
        }

        string processName;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            processName = process.ProcessName;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw new InvalidOperationException("The focused application closed before typing could start.");
        }

        var title = GetWindowTitle(window);
        var displayName = string.IsNullOrWhiteSpace(title) ? processName : $"{processName} — {title}";
        return new TargetDescriptor(ToId(window, processId), (int)processId, processName, displayName);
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
            var foreground = GetRootForegroundWindow();
            if (foreground == expectedWindow)
            {
                NativeMethods.GetWindowThreadProcessId(foreground, out var processId);
                return processId == expectedProcessId;
            }

            if (confirmation.Elapsed >= FocusChangeConfirmationDelay)
            {
                return false;
            }

            // Do not inject while a new foreground root is being confirmed. Some
            // controls make an owned Unicode/IME popup foreground before Windows has
            // connected its owner chain; the next poll resolves back to the captured
            // root. A genuine switch remains mismatched and is paused after 120 ms.
            Thread.Sleep(10);
        } while (true);
    }

    public bool StillExists(TargetDescriptor target)
    {
        if (!TryParseId(target.Id, out var window, out var expectedProcessId) || !NativeMethods.IsWindow(window))
        {
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        return processId == expectedProcessId;
    }

    private static nint GetRootForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == 0)
        {
            return 0;
        }

        var root = NativeMethods.GetAncestor(foreground, NativeMethods.GaRoot);
        while (true)
        {
            var owner = NativeMethods.GetWindow(root, NativeMethods.GwOwner);
            if (owner == 0)
            {
                return root;
            }

            root = NativeMethods.GetAncestor(owner, NativeMethods.GaRoot);
        }
    }

    private static string GetWindowTitle(nint window)
    {
        var length = NativeMethods.GetWindowTextLength(window);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new char[length + 1];
        var copied = NativeMethods.GetWindowText(window, buffer, buffer.Length);
        return copied <= 0 ? string.Empty : new string(buffer, 0, copied);
    }

    private static string ToId(nint window, uint processId) =>
        $"{window.ToInt64().ToString("X", CultureInfo.InvariantCulture)}:{processId.ToString(CultureInfo.InvariantCulture)}";

    private static bool TryParseId(string id, out nint window, out uint processId)
    {
        window = 0;
        processId = 0;
        var pieces = id.Split(':');
        return pieces.Length == 2 &&
               long.TryParse(pieces[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var windowValue) &&
               uint.TryParse(pieces[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out processId) &&
               (window = new nint(windowValue)) != 0;
    }

    private static bool TryGetIntegrityLevel(uint processId, out int integrityLevel)
    {
        integrityLevel = 0;
        var process = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, processId);
        if (process == 0)
        {
            return false;
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(process, NativeMethods.TokenQuery, out var token))
            {
                return false;
            }

            try
            {
                NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, 0, 0, out var needed);
                if (needed == 0)
                {
                    return false;
                }

                var buffer = Marshal.AllocHGlobal((int)needed);
                try
                {
                    if (!NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, buffer, needed, out _))
                    {
                        return false;
                    }

                    var label = Marshal.PtrToStructure<NativeMethods.TokenMandatoryLabel>(buffer);
                    var countPointer = NativeMethods.GetSidSubAuthorityCount(label.Label.Sid);
                    if (countPointer == 0)
                    {
                        return false;
                    }

                    var count = Marshal.ReadByte(countPointer);
                    var ridPointer = NativeMethods.GetSidSubAuthority(label.Label.Sid, (uint)(count - 1));
                    integrityLevel = Marshal.ReadInt32(ridPointer);
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }
}
