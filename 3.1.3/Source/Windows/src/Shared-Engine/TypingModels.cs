using System.Collections.ObjectModel;

namespace SilentTyper.Core;

public enum TimingMode
{
    Constant,
    HumanLike
}

public enum CorrectionLevel
{
    Low,
    Medium,
    High
}

public enum InputActionKind
{
    UnicodeText,
    Enter,
    Tab,
    Backspace
}

public enum TypingSessionState
{
    Idle,
    Preparing,
    Typing,
    Paused,
    Completed,
    Stopped,
    Faulted
}

public enum PauseReason
{
    None,
    UserRequested,
    FocusChanged,
    UnexpectedPhysicalInput,
    SystemSuspending,
    InjectionFailed,
    TargetClosed
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8
}

public enum HotkeyCommand
{
    StartOrResume = 1,
    Pause = 2,
    EmergencyStop = 3,
    Resume = 4
}

public sealed record HotkeyGesture(HotkeyModifiers Modifiers, string Key)
{
    public override string ToString() => ToDisplayString(OperatingSystem.IsMacOS());

    public string ToDisplayString(bool useMacNames)
    {
        var pieces = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) pieces.Add(useMacNames ? "Control" : "Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) pieces.Add(useMacNames ? "Option" : "Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) pieces.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Windows)) pieces.Add(useMacNames ? "Cmd" : "Win");
        pieces.Add(Key.ToUpperInvariant());
        return string.Join('+', pieces);
    }

    public static HotkeyGesture StartDefault { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "F9");
    public static HotkeyGesture ResumeDefault { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "F11");
    public static HotkeyGesture PauseDefault { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "F10");
    public static HotkeyGesture StopDefault { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, "F12");
}

public sealed record TypingOptions(
    int WordsPerMinute,
    TimingMode Mode,
    int CorrectionPercent,
    int WpmVariabilityPercent = 35,
    int SentencePauseMs = 0,
    int SentencePauseChance = 100,
    int? ExactIntervalMs = null)
{
    public const int MinimumWordsPerMinute = 10;
    public const int MaximumWordsPerMinute = 250;
    public const int MinimumCorrectionPercent = 0;
    public const int MaximumCorrectionPercent = 100;
    public const int MinimumWpmVariabilityPercent = 0;
    public const int MaximumWpmVariabilityPercent = 100;

    public void Validate()
    {
        if (ExactIntervalMs is < 12 or > 60000) throw new ArgumentOutOfRangeException(nameof(ExactIntervalMs));
        if (SentencePauseMs is < 0 or > 3000) throw new ArgumentOutOfRangeException(nameof(SentencePauseMs));
        if (SentencePauseChance is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(SentencePauseChance));
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode), "Choose constant or human-like timing.");
        if (WordsPerMinute is < MinimumWordsPerMinute or > MaximumWordsPerMinute)
        {
            throw new ArgumentOutOfRangeException(
                nameof(WordsPerMinute),
                $"WPM must be between {MinimumWordsPerMinute} and {MaximumWordsPerMinute}.");
        }

        if (CorrectionPercent is < MinimumCorrectionPercent or > MaximumCorrectionPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(CorrectionPercent),
                $"Correction percentage must be between {MinimumCorrectionPercent} and {MaximumCorrectionPercent}.");
        }

        if (WpmVariabilityPercent is < MinimumWpmVariabilityPercent or > MaximumWpmVariabilityPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(WpmVariabilityPercent),
                $"WPM variability must be between {MinimumWpmVariabilityPercent} and {MaximumWpmVariabilityPercent} percent.");
        }
    }
}

// HoldMilliseconds is how long the key stays pressed (key-down to key-up).
// The schedule gives every key its own human-sized hold; 0 means "use the
// platform default".
public sealed record InputAction(InputActionKind Kind, string? Text = null, int HoldMilliseconds = 0)
{
    public static InputAction Unicode(string text) => new(InputActionKind.UnicodeText, text);
    public static InputAction Enter { get; } = new(InputActionKind.Enter);
    public static InputAction Tab { get; } = new(InputActionKind.Tab);
    public static InputAction Backspace { get; } = new(InputActionKind.Backspace);
}

public sealed record ScheduledInput(
    TimeSpan DueAt,
    InputAction Action,
    int CompletedTextElements,
    int SourceElementIndex,
    bool IsCorrection);

public sealed class PreparedTypingRun
{
    public PreparedTypingRun(
        string normalizedText,
        IReadOnlyList<string> textElements,
        IReadOnlyList<ScheduledInput> schedule,
        TimeSpan targetDuration,
        bool hasTabs,
        int correctionCount,
        bool correctionUnavailable)
    {
        NormalizedText = normalizedText;
        TextElements = new ReadOnlyCollection<string>(textElements.ToArray());
        Schedule = new ReadOnlyCollection<ScheduledInput>(schedule.ToArray());
        TargetDuration = targetDuration;
        HasTabs = hasTabs;
        CorrectionCount = correctionCount;
        CorrectionUnavailable = correctionUnavailable;
    }

    public string NormalizedText { get; }
    public IReadOnlyList<string> TextElements { get; }
    public IReadOnlyList<ScheduledInput> Schedule { get; }
    public TimeSpan TargetDuration { get; }
    public bool HasTabs { get; }
    public int CorrectionCount { get; }
    public bool CorrectionUnavailable { get; }

    public string GetUnsentRemainder(int completedTextElements) =>
        string.Concat(TextElements.Skip(Math.Clamp(completedTextElements, 0, TextElements.Count)));
}

public sealed record TextValidationIssue(int Utf16Index, string Description);

public sealed class TextValidationException : ArgumentException
{
    public TextValidationException(IReadOnlyList<TextValidationIssue> issues)
        : base(BuildMessage(issues))
    {
        Issues = issues;
    }

    public IReadOnlyList<TextValidationIssue> Issues { get; }

    private static string BuildMessage(IReadOnlyList<TextValidationIssue> issues)
    {
        var preview = string.Join(", ", issues.Take(5).Select(issue => issue.Utf16Index + 1));
        return $"Unsupported control character{(issues.Count == 1 ? string.Empty : "s")} at position{(issues.Count == 1 ? string.Empty : "s")} {preview}.";
    }
}

public sealed record TargetDescriptor(string Id, int ProcessId, string ProcessName, string DisplayName);

public sealed record InjectionResult(bool Success, int NativeErrorCode = 0, string? Message = null)
{
    public static InjectionResult Ok { get; } = new(true);
    public static InjectionResult Failed(int errorCode, string message) => new(false, errorCode, message);
}

public sealed record SessionSnapshot(
    TypingSessionState State,
    PauseReason PauseReason,
    int CompletedTextElements,
    int TotalTextElements,
    TimeSpan ActiveElapsed,
    TimeSpan Remaining,
    string TargetName,
    string StatusMessage);

public sealed record SessionCommandResult(bool Success, string Message)
{
    public static SessionCommandResult Ok(string message) => new(true, message);
    public static SessionCommandResult Failed(string message) => new(false, message);
}
