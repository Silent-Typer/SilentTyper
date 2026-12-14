using SilentTyper.Core;

namespace SilentTyper.App.Services;

internal static class DiagnosticLog
{
    private static readonly object Sync = new();
    private const long MaximumBytes = 1_000_000;

    internal static void Write(string eventName, Exception? exception = null)
    {
        try
        {
            lock (Sync)
            {
                var directory = Path.Combine(SettingsService.GetDefaultDirectory(), "logs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "diagnostic.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaximumBytes)
                {
                    File.Move(path, Path.Combine(directory, "diagnostic.previous.log"), true);
                }

                var detail = exception is null ? string.Empty : $" | {exception}";
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} | {eventName}{detail}{Environment.NewLine}");
            }
        }
        catch
        {
            // Diagnostics must never affect typing or application startup.
        }
    }

    internal static void WriteSession(SessionSnapshot snapshot)
    {
        var timing = snapshot.State is TypingSessionState.Completed or TypingSessionState.Stopped or TypingSessionState.Faulted
            ? $" | elements={snapshot.CompletedTextElements}/{snapshot.TotalTextElements} | elapsedMs={(long)snapshot.ActiveElapsed.TotalMilliseconds}"
            : string.Empty;
        if (snapshot.PauseReason == PauseReason.InjectionFailed)
            timing += $" | {snapshot.StatusMessage}";
        Write($"Session state={snapshot.State} reason={snapshot.PauseReason}{timing}");
    }
}
