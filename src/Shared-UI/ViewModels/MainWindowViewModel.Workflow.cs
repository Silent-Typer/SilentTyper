using Avalonia.Threading;
using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static readonly int[] DelayPresets = [3, 5, 10];
    public bool IsCustomDelay { get; private set; }
    private string DelayLabel => IsCustomDelay && DelayUnit == 1
        ? $"{StartDelaySeconds * 1000:0} ms"
        : $"{FormatDelay(StartDelaySeconds)} s";
    public string CountdownAction => InvalidDelay ? "Start countdown" : $"Start countdown  ·  {DelayLabel}";

    // Selection is independent of the number, so typing "5" never hides the editor.
    public int DelayChoice
    {
        get => IsCustomDelay ? DelayPresets.Length : Array.IndexOf(DelayPresets, (int)StartDelaySeconds);
        set
        {
            if (!IsEditable || value == DelayChoice) return;
            if (value == DelayPresets.Length)
            {
                if (string.IsNullOrWhiteSpace(CustomDelayText)) CustomDelayText = FormatInput(StartDelaySeconds);
                else UseCustomDelay();
            }
            else if (value >= 0 && value < DelayPresets.Length) SelectedDelay = DelayPresets[value];
        }
    }
    private decimal _startDelaySeconds = 5;
    private decimal? _lastCustomDelay;
    private string _customDelayText = "";
    public bool InvalidDelay { get; private set; }

    private static string FormatDelay(decimal? value) =>
        value?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "";

    private static bool ValidDelay(decimal seconds) =>
        seconds is >= 0.001m and <= 3600m && decimal.Round(seconds, 3) == seconds;

    private int _delayUnit;
    public int DelayUnit
    {
        get => _delayUnit;
        set
        {
            if (!IsEditable || value is not (0 or 1) || !SetProperty(ref _delayUnit, value)) return;
            // Convert valid durations. An invalid entry can become valid in the other unit.
            if (InvalidDelay)
            {
                UseCustomDelay();
                return;
            }
            SetProperty(ref _customDelayText, FormatInput(_lastCustomDelay), nameof(CustomDelayText));
            OnPropertyChanged(nameof(CountdownAction));
        }
    }

    private string FormatInput(decimal? seconds) => FormatDelay(DelayUnit == 1 ? seconds * 1000m : seconds);

    public string CustomDelayText
    {
        get => _customDelayText;
        set
        {
            if (!IsEditable || !SetProperty(ref _customDelayText, value ?? "")) return;
            UseCustomDelay();
        }
    }

    public void UseCustomDelay()
    {
        if (!IsEditable) return;
        var input = CustomDelayText.Trim();
        var hasUnit = input.EndsWith("s", StringComparison.OrdinalIgnoreCase);
        var ms = hasUnit ? input.EndsWith("ms", StringComparison.OrdinalIgnoreCase) : DelayUnit == 1;
        if (hasUnit) input = input[..^(ms ? 2 : 1)].TrimEnd();
        if (input.Length <= 16 && decimal.TryParse(input.Replace(',', '.'),
            System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture, out var number)
            && ValidDelay(ms ? number / 1000m : number))
        {
            if (hasUnit)
            {
                SetProperty(ref _delayUnit, ms ? 1 : 0, nameof(DelayUnit));
                SetProperty(ref _customDelayText, input, nameof(CustomDelayText));
            }
            _lastCustomDelay = ms ? number / 1000m : number;
            ApplyDelay(_lastCustomDelay.Value, custom: true);
            return;
        }
        InvalidDelay = true;
        IsCustomDelay = true;
        NotifyDelayChoice();
    }

    public int? SelectedDelay
    {
        get => IsCustomDelay ? null : (int)StartDelaySeconds;
        set
        {
            if (!IsEditable || value is not (3 or 5 or 10)) return;
            if (InvalidDelay) SetProperty(ref _customDelayText, FormatInput(_lastCustomDelay), nameof(CustomDelayText));
            ApplyDelay(value.Value, custom: false);
        }
    }

    public decimal StartDelaySeconds
    {
        get => _startDelaySeconds;
        set
        {
            if (!IsEditable || !ValidDelay(value)) return;
            if (value is 3 or 5 or 10) SelectedDelay = (int)value;
            else SetCustomSeconds(value);
        }
    }

    private void SetCustomSeconds(decimal seconds)
    {
        SetProperty(ref _customDelayText, FormatInput(seconds), nameof(CustomDelayText));
        UseCustomDelay();
    }

    private void ApplyDelay(decimal value, bool custom)
    {
        IsCustomDelay = custom;
        InvalidDelay = false;
        SetProperty(ref _startDelaySeconds, value, nameof(StartDelaySeconds));
        NotifyDelayChoice();
        OnPropertyChanged(nameof(StartInstruction));
        QueueSettingsSave();
    }

    private void NotifyDelayChoice()
    {
        OnPropertyChanged(nameof(IsCustomDelay));
        OnPropertyChanged(nameof(InvalidDelay));
        OnPropertyChanged(nameof(SelectedDelay));
        OnPropertyChanged(nameof(DelayChoice));
        OnPropertyChanged(nameof(StartLabel));
        OnPropertyChanged(nameof(StyleLabel));
        OnPropertyChanged(nameof(CountdownAction));
    }

    private const string PreviewSample = "A little rhythm makes a difference. Small pauses, a quick correction, then back into the flow.";
    private long _countdownStartedAt;
    private long _previewStartedAt;
    private int _countdownSuspended;
    private readonly List<string> _previewElements = [];
    private DispatcherTimer? _countdownTimer;
    private readonly DispatcherTimer _remainingTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private int _previewGeneration;
    private DispatcherTimer? _previewTimer;
    private PreparedTypingRun? _previewRun;
    private int _previewIndex;
    private bool _isCountingDown;
    private decimal _countdownSeconds;
    private bool _isPreviewVisible;
    private bool _isPreviewRunning;
    private string _previewText = string.Empty;
    private string _previewCaption = string.Empty;

    public RelayCommand PrimaryCommand { get; private set; } = null!;
    public RelayCommand PreviewCommand { get; private set; } = null!;
    public RelayCommand DismissPreviewCommand { get; private set; } = null!;
    public RelayCommand RevertHotkeysCommand { get; private set; } = null!;
    public IReadOnlyList<string> TypingPresetOptions { get; } = ["Natural", "Thoughtful", "Fluent", "Constant", "Custom"];

    public string SelectedPreset
    {
        get => TypingPreset.Find(CurrentTypingOptions())?.Name ?? "Custom";
        set
        {
            if (!IsEditable) return;
            var preset = TypingPreset.All.FirstOrDefault(item => item.Name == value);
            if (preset is null) return;
            UseExactInterval = false;
            _activeProfile = null;
            _lastPreset = value;
            if (!KeepSpeed) WordsPerMinute = preset.Options.WordsPerMinute;
            TimingMode = preset.Options.Mode;
            CorrectionPercent = preset.Options.CorrectionPercent;
            WpmVariabilityPercent = preset.Options.WpmVariabilityPercent;
            SentencePauseMs = preset.Options.SentencePauseMs;
            SentencePauseChance = preset.Options.SentencePauseChance;
            OnPropertyChanged(nameof(SelectedPreset));
            OnPropertyChanged(nameof(PresetDescription));
        }
    }

    public string PresetDescription => TypingPreset.Find(CurrentTypingOptions())?.Description ??
        "Your own combination of pace and rhythm. Adjust the controls below.";
    public string SpeedDescription => WordsPerMinute switch
    {
        < 45 => "Slow and considered",
        < 75 => "Comfortable, conversational pace",
        < 110 => "Quick and confident",
        _ => "Very fast typing"
    };
    public bool IsCountingDown => _isCountingDown;
    public decimal CountdownSeconds => _countdownSeconds;
    public bool HasSessionProgress => _controller.Snapshot.TotalTextElements > 0;
    public bool HasSessionResult => !HasLiveSession && _sessionState is TypingSessionState.Completed or TypingSessionState.Stopped or TypingSessionState.Faulted;
    public bool HasRemainder
    {
        get
        {
            var snapshot = _controller.Snapshot;
            return !HasLiveSession && snapshot.CompletedTextElements < snapshot.TotalTextElements;
        }
    }
    public string PrimaryActionLabel => IsCountingDown ? $"Cancel · {CountdownSeconds}s" : _sessionState switch
    {
        TypingSessionState.Typing => "Pause",
        TypingSessionState.Paused => "Resume",
        TypingSessionState.Preparing => "Preparing…",
        _ => "Start typing"
    };
    public bool IsPreviewVisible { get => _isPreviewVisible; private set => SetProperty(ref _isPreviewVisible, value); }
    public bool IsPreviewRunning
    {
        get => _isPreviewRunning;
        private set
        {
            if (SetProperty(ref _isPreviewRunning, value)) OnPropertyChanged(nameof(PreviewActionLabel));
        }
    }
    private TimeSpan _played;
    private int _rate = 1;
    public bool PreviewNormal => _rate == 1;
    public bool PreviewDouble => _rate == 2;
    public bool PreviewQuad => _rate == 4;
    public string PreviewActionLabel => IsPreviewRunning ? "Pause" :
        _previewRun != null && _previewIndex < _previewRun.Schedule.Count ? "Continue" : "Play again";
    private TimeSpan Playhead => _played + (IsPreviewRunning ? _timeProvider.GetElapsedTime(_previewStartedAt) * _rate : TimeSpan.Zero);
    public void ChangeRate(int rate)
    {
        if (rate is not (1 or 2 or 4)) return;
        _played = Playhead;
        _previewStartedAt = _timeProvider.GetTimestamp();
        _rate = rate;
        OnPropertyChanged(nameof(PreviewNormal));
        OnPropertyChanged(nameof(PreviewDouble));
        OnPropertyChanged(nameof(PreviewQuad));
    }
    public void RestartPreview() { StopPreview(); TogglePreview(); }

    private string _durationFeedback = "";
    public string DurationFeedback { get => _durationFeedback; private set => SetProperty(ref _durationFeedback, value); }
    public void FitDuration(double seconds)
    {
        var pauses = _pauseCounts[SentencePauseChance] * (double)SentencePauseMs / 1000;
        var available = seconds - pauses;
        if (CharacterCount == 0 || available < 12d * CharacterCount / 250 || available > 12d * CharacterCount / 10)
        {
            DurationFeedback = CharacterCount == 0 ? "Add a draft first." :
                $"Choose {pauses + 12d * CharacterCount / 250:0.##}–{pauses + 1.2 * CharacterCount:0.##} seconds including pauses.";
            return;
        }
        UseExactInterval = false;
        WordsPerMinute = (int)Math.Round(12d * CharacterCount / available);
        var estimate = pauses + 12d * CharacterCount / WordsPerMinute;
        DurationFeedback = $"≈ {estimate:0.##} s at {WordsPerMinute} wpm including pauses. Countdown excluded.";
    }
    public string PreviewText { get => _previewText; private set => SetProperty(ref _previewText, value); }
    public string PreviewCaption { get => _previewCaption; private set => SetProperty(ref _previewCaption, value); }

    private void InitializeWorkflow()
    {
        InitializeWorkspace();
        PrimaryCommand = new RelayCommand(HandlePrimaryAction, () =>
            IsCountingDown || _sessionState is TypingSessionState.Typing or TypingSessionState.Paused ||
            (IsEditable && CharacterCount > 0 && !HasValidationMessage));
        PreviewCommand = new RelayCommand(TogglePreview, () => IsEditable && !HasValidationMessage);
        DismissPreviewCommand = new RelayCommand(StopPreview);
        RevertHotkeysCommand = new RelayCommand(() =>
        {
            _suppressHotkeyDirty = true;
            StartHotkey = AppliedStartHotkey;
            ResumeHotkey = AppliedResumeHotkey;
            PauseHotkey = AppliedPauseHotkey;
            StopHotkey = AppliedStopHotkey;
            _suppressHotkeyDirty = false;
            OnPropertyChanged(nameof(HotkeyChangesPending));
            HotkeyStatus = HotkeysAvailable ? "Shortcuts are active in every application." : "Choose available shortcuts and apply them.";
        }, () => !HasLiveSession);
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _countdownTimer.Tick += OnCountdownTick;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _previewTimer.Tick += OnPreviewTick;
        _remainingTimer.Tick += (_, _) =>
        {
            if (_controller.TryReadSnapshot() is { } snapshot)
                RemainingText = CountdownText(snapshot.Remaining);
        };
    }

    private TypingOptions CurrentTypingOptions() => new(WordsPerMinute, TimingMode, CorrectionPercent, WpmVariabilityPercent, SentencePauseMs, SentencePauseChance, UseExactInterval ? ExactIntervalMs : null);

    private void TypingOptionsChanged()
    {
        DurationFeedback = "";
        RecalculateEstimate();
        OnPropertyChanged(nameof(PauseLengthLabel));
        OnPropertyChanged(nameof(PauseChanceLabel));
        StopPreview();
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(PresetDescription));
        OnPropertyChanged(nameof(SpeedDescription));
        OnPropertyChanged(nameof(StyleLabel));
    }

    private void HandlePrimaryAction()
    {
        if (Installing) return;
        if (IsCountingDown)
        {
            CancelCountdown();
            return;
        }
        if (_sessionState == TypingSessionState.Typing)
        {
            _controller.Pause();
            return;
        }
        if (_sessionState != TypingSessionState.Paused && (CharacterCount == 0 || HasValidationMessage)) return;

        if (HasRecovery || !SafetyReady()) return;
        if ((_sessionState != TypingSessionState.Paused && InvalidDelay) || !CheckTypingPermission()) return;
        if (HasSessionResult) _controller.Reset();
        GuardUnavailable = false;
        StopPreview();
        ShowDraftCommand.Execute(null);
        _isCountingDown = true;
        _countdownSeconds = StartDelaySeconds;
        _countdownStartedAt = _timeProvider.GetTimestamp();
        Volatile.Write(ref _countdownSuspended, 0);
        IsEditable = false;
        StateLabel = "Starting soon";
#if MACOS
        _lastPeek = -1;
        _candidate = null;
#endif
        Destination = "Choose a destination";
        StatusText = CancelHint;
        NotifyCountdown();
        if (_countdownTimer is not null)
        {
            _countdownTimer.Interval = TimeSpan.FromMilliseconds(Math.Min(100, (double)StartDelaySeconds * 1000));
            _countdownTimer.Start();
        }
    }

    private void OnCountdownTick(object? sender, EventArgs eventArgs) => CheckCountdown();

    internal void CheckCountdown()
    {
        if (_disposed || !IsCountingDown) return;
        var elapsed = _timeProvider.GetElapsedTime(_countdownStartedAt).TotalSeconds;
        if (Volatile.Read(ref _countdownSuspended) != 0 || elapsed > (double)StartDelaySeconds + 2d)
        {
            CancelCountdown();
            StatusText = "Countdown cancelled after an interruption. Start again when ready.";
            return;
        }
        var remaining = (double)StartDelaySeconds - elapsed;
#if MACOS
        if (_targets is SilentTyper.Platform.MacOS.MacOSForegroundTargetService mac &&
            (remaining <= 0 || elapsed - _lastPeek >= 0.3))
        {
            _lastPeek = elapsed;
            try
            {
                var current = mac.Peek();
                if (_candidate != null && (current == null || ((LockDestination || remaining <= 0) && current.Id != _candidate.Id)))
                {
                    CancelCountdown();
                    StatusText = "Destination changed or closed. Start again in the intended field.";
                    return;
                }
                if (current != null)
                {
                    _candidate = current;
                    Destination = current.DisplayName;
                    OnPropertyChanged(nameof(Destination));
                    OnPropertyChanged(nameof(StartInstruction));
                }
            }
            catch (Exception)
            {
                CancelCountdown();
                StatusText = "Could not verify the destination.";
                return;
            }
        }
#endif
        if (remaining <= 0)
        {
            _ = StartOrResumeAsync(countdownElapsed: true);
            return;
        }
        if (remaining < 0.1 && _countdownTimer is not null)
            _countdownTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, remaining * 1000));
        var seconds = StartDelaySeconds % 1 == 0
            ? (decimal)Math.Ceiling(remaining)
            : Math.Max(0.001m, StartDelaySeconds - (decimal)Math.Floor(elapsed * 10) / 10m);
        if (seconds == _countdownSeconds) return;
        _countdownSeconds = seconds;
        OnPropertyChanged(nameof(CountdownSeconds));
        OnPropertyChanged(nameof(SessionHeading));
        OnPropertyChanged(nameof(PrimaryActionLabel));
    }

    public void CancelCountdown(bool restoreStatus = true)
    {
        _countdownTimer?.Stop();
        if (!_isCountingDown) return;
        _isCountingDown = false;
        _countdownSeconds = 0;
        if (restoreStatus)
        {
            _selection = null;
            AllowUnprotectedAttempt = false;
#if MACOS
            if (_targets is SilentTyper.Platform.MacOS.MacOSForegroundTargetService mac) mac.ForgetConfirmation();
            OnPropertyChanged(nameof(CanConfirmField));
#endif
            UpdateSnapshot(_controller.Snapshot);
            if (_sessionState != TypingSessionState.Paused) StatusText = "Countdown cancelled. Your draft is ready.";
        }
        NotifyCountdown();
    }

    private void NotifyCountdown()
    {
        OnPropertyChanged(nameof(IsCountingDown));
        OnPropertyChanged(nameof(CountdownSeconds));
        OnPropertyChanged(nameof(SessionHeading));
        OnPropertyChanged(nameof(HasLiveSession));
        OnPropertyChanged(nameof(HasStatusDetail));
        OnPropertyChanged(nameof(StateBrush));
        ClearTextCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
        ApplyHotkeysCommand.RaiseCanExecuteChanged();
        RefreshWorkflowCommands();
    }

    private void RefreshWorkflowCommands()
    {
        OnPropertyChanged(nameof(StartInstruction));
        OnPropertyChanged(nameof(Finished));
        OnPropertyChanged(nameof(PrimaryActionLabel));
        OnPropertyChanged(nameof(HasSessionProgress));
        OnPropertyChanged(nameof(HasSessionResult));
        OnPropertyChanged(nameof(HasRemainder));
        OnPropertyChanged(nameof(SessionHeading));
        OnPropertyChanged(nameof(SessionDescription));
        PrimaryCommand?.RaiseCanExecuteChanged();
        PreviewCommand?.RaiseCanExecuteChanged();
        RevertHotkeysCommand?.RaiseCanExecuteChanged();
        UseRemainderCommand.RaiseCanExecuteChanged();
    }

    private async void TogglePreview()
    {
        if (IsPreviewRunning)
        {
            _played = Playhead;
            _previewTimer?.Stop();
            IsPreviewRunning = false;
            return;
        }
        if (_previewRun != null && _previewIndex < _previewRun.Schedule.Count)
        {
            _previewStartedAt = _timeProvider.GetTimestamp();
            IsPreviewRunning = true;
            _previewTimer?.Start();
            return;
        }
        _played = TimeSpan.Zero;
        _previewRun = null;
        var generation = ++_previewGeneration;
        var sample = SourceText.Length == 0 ? PreviewSample : SourceText;
        var options = CurrentTypingOptions();
        var seed = _planSeed;
        IsPreviewRunning = true;
        PreviewText = string.Empty;
        PreviewCaption = "Preparing rhythm…";
        try
        {
            PreparedTypingRun Build() => new TextScheduleBuilder().Prepare(sample, options, seed);
            var run = sample.Length >= 1000 ? await Task.Run(Build) : Build();
            if (_disposed || generation != _previewGeneration) return;
            _previewRun = run;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            if (generation != _previewGeneration) return;
            StopPreview();
            StatusText = exception.Message;
            return;
        }
        _previewElements.Clear();
        _previewIndex = 0;
        PreviewText = string.Empty;
        PreviewCaption = $"Local only · {CountdownText(_previewRun.TargetDuration)}";
        IsPreviewVisible = true;
        IsPreviewRunning = true;
        _previewStartedAt = _timeProvider.GetTimestamp();
        _previewTimer?.Start();
    }

    private void OnPreviewTick(object? sender, EventArgs eventArgs) => CheckPreview();

    internal void CheckPreview()
    {
        if (_disposed || !IsPreviewRunning || _previewRun is null) return;
        var elapsed = Playhead;
        var before = _previewIndex;
        bool More() => _previewIndex < _previewRun.Schedule.Count;
        while (More() && _previewRun.Schedule[_previewIndex].DueAt <= elapsed)
        {
            var action = _previewRun.Schedule[_previewIndex++].Action;
            switch (action.Kind)
            {
                case InputActionKind.UnicodeText:
                    _previewElements.AddRange(TextScheduleBuilder.ParseTextElements(action.Text ?? string.Empty));
                    break;
                case InputActionKind.Enter: _previewElements.Add("\n"); break;
                case InputActionKind.Tab: _previewElements.Add("\t"); break;
                case InputActionKind.Backspace:
                    if (_previewElements.Count > 0) _previewElements.RemoveAt(_previewElements.Count - 1);
                    break;
            }
        }
        if (before != _previewIndex)
        {
            PreviewText = string.Concat(_previewElements.TakeLast(240));
            PreviewCaption = $"{_previewRun.Schedule[_previewIndex - 1].CompletedTextElements:N0} of {_previewRun.TextElements.Count:N0} characters  ·  {CountdownText(_previewRun.TargetDuration)} at 1×";
        }
        if (More()) return;
        _previewTimer?.Stop();
        IsPreviewRunning = false;
        PreviewCaption = "Preview complete · no keystrokes sent";
    }

    private void StopPreview()
    {
        _previewGeneration++;
        _previewTimer?.Stop();
        IsPreviewRunning = false;
        IsPreviewVisible = false;
        _previewRun = null;
    }

    private void DisposeWorkflow()
    {
        _remainingTimer.Stop();
        _permissionTimer?.Stop();
        _countdownTimer?.Stop();
        if (_countdownTimer is not null) _countdownTimer.Tick -= OnCountdownTick;
        _previewTimer?.Stop();
        if (_previewTimer is not null) _previewTimer.Tick -= OnPreviewTick;
    }

    private void OnWorkflowSuspending(object? sender, EventArgs eventArgs)
    {
        // Set the flag immediately, before a queued timer tick can expire after
        // wake. The UI-thread callback then restores the visible idle/paused state.
        Volatile.Write(ref _countdownSuspended, 1);
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            if (IsCountingDown)
            {
                CancelCountdown();
                StatusText = "Countdown cancelled when the computer went to sleep.";
            }
            StopPreview();
        });
    }
}
