using System.Globalization;
using Avalonia.Media;
using Avalonia.Threading;
using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly Dictionary<HotkeyCommand, HotkeyGesture> _hotkeys;
    private readonly IGlobalHotkeyService _hotkeyService;
    private readonly IStatusCueService _cues;
    private readonly TypingSessionController _controller;
    private readonly ISystemSessionMonitor _systemMonitor;
    private readonly TimeProvider _timeProvider;
    private readonly SilentTyper.Core.IPermissionService _permissions;
    private CancellationTokenSource? _draftDebounce;
    private CancellationTokenSource? _settingsDebounce;
    private string _sourceText = string.Empty;
    private int _wordsPerMinute;
    private TimingMode _timingMode;
    private int _correctionPercent;
    private int _wpmVariabilityPercent;
    private int _sentencePauseMs, _sentencePauseChance, _planSeed;
    private readonly int[] _pauseCounts = new int[101];

    public int SentencePauseMs
    {
        get => _sentencePauseMs;
        set
        {
            if (!SetProperty(ref _sentencePauseMs, Math.Clamp(value, 0, 3000))) return;
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    public int SentencePauseChance
    {
        get => _sentencePauseChance;
        set
        {
            if (!SetProperty(ref _sentencePauseChance, Math.Clamp(value, 0, 100))) return;
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    public string PauseLengthLabel => SentencePauseMs == 0 ? "Off" : $"{SentencePauseMs} ms";
    public string PauseChanceLabel => SentencePauseChance switch
    {
        0 => "Never", 100 => "Every sentence", _ => $"{SentencePauseChance}%"
    };
    private bool _soundsEnabled;
    private bool _autosaveDraft;
    private bool _minimizeToTray;
    private bool _hotkeysAvailable;
    private string _startHotkey = string.Empty;
    private string _resumeHotkey = string.Empty;
    private string _pauseHotkey = string.Empty;
    private string _stopHotkey = string.Empty;
    private string _hotkeyStatus = string.Empty;
    private string _statusText = "Write your draft, choose a pace, then start.";
    private string _stateLabel = "Ready";
    private string _targetText = "Choose a destination when you start";
    private string _progressText = "0 / 0";
    private string _elapsedText = "00:00";
    private string _remainingText = "00:00";
    private double _progressPercent;
    private bool _isEditable = true;
    private bool _hasTabs;
    private int _characterCount;
    private int _lineCount;
    private int _conventionalWordCount;
    private int _wordCount;
    private string _estimatedDuration = "00:00";
    private string _validationMessage = string.Empty;
    private bool _disposed;
    private bool _suppressHotkeyDirty;
    private long _settingsRevision;
    private TypingSessionState _sessionState = TypingSessionState.Idle;
    private TypingSessionState _lastLoggedState = TypingSessionState.Idle;

    private static readonly IBrush ReadyStateBrush = new SolidColorBrush(Color.Parse("#75E6A0"));
    private static readonly IBrush ActiveStateBrush = new SolidColorBrush(Color.Parse("#75E6A0"));
    private static readonly IBrush PausedStateBrush = new SolidColorBrush(Color.Parse("#FFCE7A"));
    private static readonly IBrush ErrorStateBrush = new SolidColorBrush(Color.Parse("#FF8588"));
    private static readonly IBrush NeutralStateBrush = new SolidColorBrush(Color.Parse("#888888"));

    public MainWindowViewModel(SettingsService settingsService,
        Func<IReadOnlyDictionary<HotkeyCommand, HotkeyGesture>, DesktopServices>? createServices = null,
        TimeProvider? timeProvider = null)
    {
        _settingsService = settingsService;
        _timeProvider = timeProvider ?? TimeProvider.System;
        var settings = settingsService.Load();
        _automaticChecks = settings.AutomaticChecks;
        _hideWarnings = settings.HideKeyWarnings;
        _notify = settings.NotifyOnCompletion;
        FirstLaunch = createServices == null && !settings.WelcomeSeen;
        _strictProtection = settings.StrictProtection;
        _keepSpeed = settings.KeepSpeed;
        _editorSize = Math.Clamp(settings.EditorSize, 13, 32);
        _float = settings.FloatingControls;
        _useExactInterval = settings.UseExactInterval;
        _exactIntervalMs = Math.Clamp(settings.ExactIntervalMs, 12, 60000);
        _wordsPerMinute = settings.WordsPerMinute;
        _startDelaySeconds = ValidDelay(settings.StartDelaySeconds) ? settings.StartDelaySeconds : 5;
        _lastCustomDelay = settings.LastCustomDelaySeconds is decimal saved && ValidDelay(saved)
            ? saved : _startDelaySeconds is 3 or 5 or 10 ? null : _startDelaySeconds;
        IsCustomDelay = _startDelaySeconds is not (3 or 5 or 10) || settings.UseCustomStartDelay;
        if (IsCustomDelay) _lastCustomDelay = _startDelaySeconds;
        _customDelayText = FormatDelay(_lastCustomDelay);
        _timingMode = settings.TimingMode;
        _correctionPercent = settings.CorrectionPercent;
        _wpmVariabilityPercent = settings.WpmVariabilityPercent;
        var defaults = (TimingMode == TimingMode.Constant ? TypingPreset.All[3] :
            TypingPreset.All.FirstOrDefault(p => p.Options.WpmVariabilityPercent == WpmVariabilityPercent &&
                p.Options.Mode == TimingMode.HumanLike) ?? TypingPreset.All[0]).Options;
        _sentencePauseMs = Math.Clamp(settings.SentencePauseMs ?? defaults.SentencePauseMs, 0, 3000);
        _sentencePauseChance = Math.Clamp(settings.SentencePauseChance ?? defaults.SentencePauseChance, 0, 100);
        _soundsEnabled = settings.SoundsEnabled;
        _autosaveDraft = settings.AutosaveDraft;
        _minimizeToTray = settings.MinimizeToTray;
        _appearance = settings.Appearance;
        _startHotkey = settings.StartHotkey;
        _resumeHotkey = settings.ResumeHotkey;
        _pauseHotkey = settings.PauseHotkey;
        _stopHotkey = settings.StopHotkey;
        _sourceText = _autosaveDraft ? settingsService.LoadDraft() : string.Empty;

        _hotkeys = CreateHotkeyMapOrDefaults();
        var services = (createServices ?? DesktopServices.Create)(_hotkeys);
        _targets = services.Targets;
        _cues = services.StatusCues;
        _cues.Enabled = _soundsEnabled;
        _systemMonitor = services.SessionMonitor;
        _controller = new TypingSessionController(
            new TextScheduleBuilder(),
            services.Injector,
            services.Targets,
            services.InputGuard,
            _systemMonitor,
            _cues);
        _hotkeyService = services.Hotkeys;
        _permissions = services.Permissions;
        _systemMonitor.Suspending += OnWorkflowSuspending;
        _controller.SnapshotChanged += OnSnapshotChanged;

        _hotkeyService.CommandPressed += OnHotkeyCommand;
        if (!_hotkeyService.Register(_hotkeys, out var registrationError))
        {
            _hotkeyStatus = registrationError;
            _statusText = "Choose an available combination in Shortcuts.";
        }
        else
        {
            _hotkeysAvailable = true;
            _hotkeyStatus = "Shortcuts are active in every application.";
        }

        ClearTextCommand = new RelayCommand(ClearDraft, () => IsEditable && SourceText.Length > 0);
        PauseCommand = new RelayCommand(() => _controller.Pause(), () => _controller.Snapshot.State == TypingSessionState.Typing);
        StopCommand = new RelayCommand(Stop, () => HasLiveSession);
        ResetCommand = new RelayCommand(() => { ClearRecovery(); _controller.Reset(); }, () => !HasLiveSession);
        UseRemainderCommand = new RelayCommand(UseUnsentRemainder, () => HasRemainder);
        ApplyHotkeysCommand = new RelayCommand(ApplyHotkeys, () => !HasLiveSession);
        ClearSavedDraftCommand = new RelayCommand(() =>
        {
            _draftDebounce?.Cancel();
            AutosaveDraft = false;
            ClearRecovery();
            _settingsService.DeleteDraft();
            StatusText = "Saved draft cleared. Draft restoration is now off.";
        });

        InitializeWorkflow();
        RecalculateTextMetrics();
        LoadWorkspace();
    }

    public IReadOnlyList<string> TimingModeOptions { get; } = ["Constant", "Human-like"];
    public RelayCommand ClearTextCommand { get; }
    public RelayCommand PauseCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand UseRemainderCommand { get; }
    public RelayCommand ApplyHotkeysCommand { get; }
    public RelayCommand ClearSavedDraftCommand { get; }

    public string SourceText
    {
        get => _sourceText;
        set
        {
            if (!IsEditable || !SetProperty(ref _sourceText, value)) return;
            _selection = null;
            GuardUnavailable = false;
#if MACOS
            if (_targets is SilentTyper.Platform.MacOS.MacOSForegroundTargetService mac) mac.ForgetConfirmation();
            OnPropertyChanged(nameof(CanConfirmField));
#endif
            if (!HasRecovery && _sessionFingerprint is not null) ClearRecovery();
            if (!HasRecovery && HasSessionResult) { _sessionText = ""; _controller.Reset(); }
            if (HasRecovery && PersistDraft && _original != null && !_savedOriginal)
            {
                _savedOriginal = true;
                _settingsService.SaveProgress(new RecoveryPoint(RecoveryPoint.Identify(_original), _checkpoint, _original), true);
            }
            if (value != _undoExpectedDraft) _draftBeforeChange = null;
            RecalculateTextMetrics();
            OnPropertyChanged(nameof(IsDraftEmpty));
            OnPropertyChanged(nameof(CanOpenCountdown));
            NotifyDraftUndo();
            OnPropertyChanged(nameof(DraftStorageLabel));
            ClearTextCommand.RaiseCanExecuteChanged();
            StopPreview();
            RefreshWorkflowCommands();
            QueueDraftSave();
        }
    }

    public int WordsPerMinute
    {
        get => _wordsPerMinute;
        set
        {
            var valid = Math.Clamp(value, 10, 250);
            if (!SetProperty(ref _wordsPerMinute, valid)) return;
            OnPropertyChanged(nameof(WordsPerMinuteLabel));
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    private bool _useExactInterval;
    private int _exactIntervalMs;

    public bool UseExactInterval
    {
        get => _useExactInterval;
        set
        {
            if (SetProperty(ref _useExactInterval, value)) IntervalChanged();
        }
    }

    public int ExactIntervalMs
    {
        get => _exactIntervalMs;
        set
        {
            if (SetProperty(ref _exactIntervalMs, Math.Clamp(value, 12, 60000))) IntervalChanged();
        }
    }

    private void IntervalChanged()
    {
        OnPropertyChanged(nameof(WordsPerMinuteLabel));
        TypingOptionsChanged();
        QueueSettingsSave();
    }

    public string WordsPerMinuteLabel => UseExactInterval ? $"{ExactIntervalMs} ms" : $"{WordsPerMinute} wpm";

    public TimingMode TimingMode
    {
        get => _timingMode;
        set
        {
            if (!SetProperty(ref _timingMode, value)) return;
            OnPropertyChanged(nameof(TimingModeSelection));
            OnPropertyChanged(nameof(IsHumanLike));
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    public string TimingModeSelection
    {
        get => TimingMode == TimingMode.HumanLike ? "Human-like" : "Constant";
        set => TimingMode = string.Equals(value, "Human-like", StringComparison.Ordinal)
            ? TimingMode.HumanLike
            : TimingMode.Constant;
    }

    public int CorrectionPercent
    {
        get => _correctionPercent;
        set
        {
            var valid = Math.Clamp(value, 0, 100);
            if (!SetProperty(ref _correctionPercent, valid)) return;
            OnPropertyChanged(nameof(CorrectionPercentLabel));
            OnPropertyChanged(nameof(CorrectionIntensityLabel));
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    public string CorrectionPercentLabel => $"{CorrectionPercent}%";

    public string CorrectionIntensityLabel => CorrectionPercent switch
    {
        0 => "No added mistakes",
        <= 3 => "Occasional typos",
        <= 7 => "Frequent corrections",
        <= 15 => "Very frequent corrections",
        < 100 => "Deliberately heavy corrections",
        _ => "Every eligible letter"
    };

    public int WpmVariabilityPercent
    {
        get => _wpmVariabilityPercent;
        set
        {
            var valid = Math.Clamp(value, 0, 100);
            if (!SetProperty(ref _wpmVariabilityPercent, valid)) return;
            OnPropertyChanged(nameof(WpmVariabilityPercentLabel));
            OnPropertyChanged(nameof(WpmVariabilityIntensityLabel));
            TypingOptionsChanged();
            QueueSettingsSave();
        }
    }

    public string WpmVariabilityPercentLabel => $"{WpmVariabilityPercent}%";

    public string WpmVariabilityIntensityLabel => WpmVariabilityPercent switch
    {
        0 => "No extra speed drift",
        <= 20 => "Gentle speed drift",
        <= 45 => "Natural human rhythm",
        <= 70 => "Expressive pace changes",
        < 100 => "Dramatic bursts and pauses",
        _ => "Maximum variability"
    };

    public bool IsHumanLike => TimingMode == TimingMode.HumanLike;

    public bool SoundsEnabled
    {
        get => _soundsEnabled;
        set
        {
            if (!SetProperty(ref _soundsEnabled, value)) return;
            _cues.Enabled = value;
            QueueSettingsSave();
        }
    }

    public bool AutosaveDraft
    {
        get => _autosaveDraft;
        set
        {
            if (!SetProperty(ref _autosaveDraft, value)) return;
            OnPropertyChanged(nameof(DraftStorageLabel));
            _draftDebounce?.Cancel();
            if (value) { if (!PrivateSession) _settingsService.SaveDraft(SourceText); }
            else
            {
                ClearRecovery();
                _settingsService.DeleteDraft();
            }
            QueueSettingsSave();
        }
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (SetProperty(ref _minimizeToTray, value)) QueueSettingsSave();
        }
    }

    public string StartHotkey
    {
        get => _startHotkey;
        set
        {
            if (!SetProperty(ref _startHotkey, value)) return;
            MarkHotkeysPending();
        }
    }
    public string ResumeHotkey
    {
        get => _resumeHotkey;
        set { if (SetProperty(ref _resumeHotkey, value)) MarkHotkeysPending(); }
    }
    public string AppliedResumeHotkey => AppliedGesture(HotkeyCommand.Resume, HotkeyGesture.ResumeDefault).ToString();
    public string PauseHotkey
    {
        get => _pauseHotkey;
        set
        {
            if (SetProperty(ref _pauseHotkey, value)) MarkHotkeysPending();
        }
    }

    public string StopHotkey
    {
        get => _stopHotkey;
        set
        {
            if (SetProperty(ref _stopHotkey, value)) MarkHotkeysPending();
        }
    }

    public string AppliedStartHotkey => _hotkeys.TryGetValue(HotkeyCommand.StartOrResume, out var gesture)
        ? gesture.ToString()
        : HotkeyGesture.StartDefault.ToString();
    public string AppliedPauseHotkey => AppliedGesture(HotkeyCommand.Pause, HotkeyGesture.PauseDefault).ToString();
    public string AppliedStopHotkey => AppliedGesture(HotkeyCommand.EmergencyStop, HotkeyGesture.StopDefault).ToString();
    public bool HotkeysAvailable
    {
        get => _hotkeysAvailable;
        private set
        {
            if (SetProperty(ref _hotkeysAvailable, value)) OnPropertyChanged(nameof(StartInstruction));
        }
    }
    public bool HotkeyChangesPending =>
        !string.Equals(StartHotkey, AppliedStartHotkey, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(ResumeHotkey, AppliedResumeHotkey, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(PauseHotkey, AppliedPauseHotkey, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(StopHotkey, AppliedStopHotkey, StringComparison.OrdinalIgnoreCase);
    public string HotkeyStatus { get => _hotkeyStatus; private set => SetProperty(ref _hotkeyStatus, value); }
    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (SetProperty(ref _statusText, value)) OnPropertyChanged(nameof(HasStatusDetail));
        }
    }
    public bool HasStatusDetail => HasLiveSession || HasSessionResult ||
        StatusText != "Write your draft, choose a pace, then start.";
    public string StateLabel { get => _stateLabel; private set => SetProperty(ref _stateLabel, value); }
    public string TargetText { get => _targetText; private set => SetProperty(ref _targetText, value); }
    public string ProgressText { get => _progressText; private set => SetProperty(ref _progressText, value); }
    public string ElapsedText { get => _elapsedText; private set => SetProperty(ref _elapsedText, value); }
    public string RemainingText { get => _remainingText; private set => SetProperty(ref _remainingText, value); }
    public double ProgressPercent { get => _progressPercent; private set => SetProperty(ref _progressPercent, value); }
    public bool Finished => _sessionState == TypingSessionState.Completed && !IsCountingDown;
    public bool IsTyping => _sessionState == TypingSessionState.Typing;
    public bool IsEditable { get => _isEditable; private set { if (SetProperty(ref _isEditable, value)) OnPropertyChanged(nameof(ShowUpdateOffer)); } }
    public bool FirstLaunch { get; }
    public string KeyWarning => HasTabs ? "Tab can change fields. Return may submit text." : "Return may submit text in some apps.";
    public bool ShowKeyWarning => !HideKeyWarnings && (HasTabs || LineCount > 1);
    public bool HasTabs { get => _hasTabs; private set => SetProperty(ref _hasTabs, value); }
    public int CharacterCount { get => _characterCount; private set => SetProperty(ref _characterCount, value); }
    public string LinesLabel => LineCount == 1 ? "1 line" : $"{LineCount:N0} lines";
    public int LineCount { get => _lineCount; private set => SetProperty(ref _lineCount, value); }
    public int ConventionalWordCount { get => _conventionalWordCount; private set => SetProperty(ref _conventionalWordCount, value); }
    public string DraftCount => WordCount == 1 ? "1 word" : $"{WordCount:N0} words";
    public int WordCount
    {
        get => _wordCount;
        private set { if (SetProperty(ref _wordCount, value)) OnPropertyChanged(nameof(DraftCount)); }
    }
    public string EstimatedDuration { get => _estimatedDuration; private set => SetProperty(ref _estimatedDuration, value); }
    public string ValidationMessage { get => _validationMessage; private set => SetProperty(ref _validationMessage, value); }
    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);
    public bool HasLiveSession => IsCountingDown || _controller.Snapshot.State is TypingSessionState.Preparing or TypingSessionState.Typing or TypingSessionState.Paused;
    private string DisplayKeys(string gesture) => IsMac ? gesture.Replace("Control+", "⌃").Replace("Option+", "⌥")
        .Replace("Shift+", "⇧").Replace("Command+", "⌘").Replace("Cmd+", "⌘") : gesture;
    public string PauseKeys => DisplayKeys(AppliedPauseHotkey);
    public string StopKeys => DisplayKeys(AppliedStopHotkey);
    public string StartInstruction => IsCountingDown
        ? $"{CancelHint} · Focus the intended field · {Destination}"
        : _sessionState switch
        {
            TypingSessionState.Typing when !HotkeysAvailable => "Keep your destination focused. Switch back to SilentTyper to pause or stop.",
            TypingSessionState.Typing => $"Keep your destination focused. {AppliedPauseHotkey} pauses; {AppliedStopHotkey} stops.",
            TypingSessionState.Preparing => "Preparing your text and checking the destination…",
            TypingSessionState.Paused when HotkeysAvailable => $"Return to {TargetText}, then press {DisplayKeys(AppliedResumeHotkey)} to resume.",
            TypingSessionState.Paused => "Click Resume, then return to your original destination during the countdown.",
            TypingSessionState.Completed => "Edit your draft to type again, or open a new text file.",
            TypingSessionState.Stopped or TypingSessionState.Faulted when HasRemainder => "Recover the remaining text below to continue in a new session.",
            _ when CharacterCount == 0 => "Add a draft to enable Start. You can try a sample rhythm at any time.",
            _ when HotkeysAvailable => $"Start gives you {StartDelaySeconds} seconds to focus your destination. Or use {AppliedStartHotkey} there.",
            _ => $"Start gives you {StartDelaySeconds} seconds to focus your destination. Set up shortcuts in Settings for an immediate start."
        };
    public IBrush StateBrush => IsCountingDown ? ActiveStateBrush : _sessionState switch
    {
        TypingSessionState.Idle or TypingSessionState.Completed => ReadyStateBrush,
        TypingSessionState.Preparing or TypingSessionState.Typing => ActiveStateBrush,
        TypingSessionState.Paused => PausedStateBrush,
        TypingSessionState.Faulted => ErrorStateBrush,
        _ => NeutralStateBrush
    };

    public void Stop()
    {
        if (IsCountingDown) CancelCountdown();
        else if (HasLiveSession) _controller.Stop();
    }

    public void PauseOrResumeFromTray()
    {
        if (IsCountingDown)
        {
            CancelCountdown();
            return;
        }
        var snapshot = _controller.Snapshot;
        if (snapshot.State == TypingSessionState.Typing) _controller.Pause();
        else if (snapshot.State == TypingSessionState.Paused) StartOrResume();
    }

    public void StartOrResume() => _ = StartOrResumeAsync();

    private async Task StartOrResumeAsync(bool countdownElapsed = false)
    {
        if (_disposed || Installing || HasRecovery || !CheckTypingPermission() || !SafetyReady()) return;
        CancelCountdown(restoreStatus: false);
        StopPreview();
        // Draft and preference changes already queue a save, and Dispose flushes both.
        // Keep disk I/O out of the path between countdown expiry and target capture.
        _controller.RequireGuard = StrictProtection || !HotkeysAvailable || !AllowUnprotectedAttempt;
        AllowUnprotectedAttempt = false;
        GuardUnavailable = false;
        if (_sessionState != TypingSessionState.Paused)
        {
            _sessionText = _selection ?? SourceText;
            _pauseCount = 0;
        }
#if MACOS
        if (_targets is SilentTyper.Platform.MacOS.MacOSForegroundTargetService mac)
            mac.ExpectedWindow = countdownElapsed && _sessionState != TypingSessionState.Paused ? _candidate?.Id : null;
#endif
        var currentDraft = _sessionText;
        var result = await _controller.StartOrResumeAsync(
            currentDraft,
            CurrentTypingOptions(), _planSeed, countdownElapsed);
        if (!_disposed) GuardUnavailable = !result.Success && result.Message == TypingSessionController.GuardFailure &&
            !StrictProtection && HotkeysAvailable;
        if (!CanConfirmField && !GuardUnavailable) _selection = null;
        OnPropertyChanged(nameof(CanConfirmField));
        if (!_disposed && !result.Success && _controller.Snapshot.State is TypingSessionState.Faulted or TypingSessionState.Paused) StatusText = result.Message;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _installation?.Cancel();
        _installation?.Dispose();
        _updateRequest?.Cancel();
        _updateClient?.Dispose();
        DisposeWorkflow();
        _draftDebounce?.Cancel();
        _settingsDebounce?.Cancel();
        if (PersistDraft) _settingsService.SaveDraft(SourceText);
        SaveSettingsNow();
        _hotkeyService.CommandPressed -= OnHotkeyCommand;
        _hotkeyService.Dispose();
        _controller.SnapshotChanged -= OnSnapshotChanged;
        _systemMonitor.Suspending -= OnWorkflowSuspending;
        _controller.Dispose();
        _draftDebounce?.Dispose();
        _settingsDebounce?.Dispose();
    }

    private Dictionary<HotkeyCommand, HotkeyGesture> CreateHotkeyMapOrDefaults()
    {
        if (!HotkeyGestureParser.TryParse(StartHotkey, out var start, out _) ||
            !HotkeyGestureParser.TryParse(ResumeHotkey, out var resume, out _) ||
            !HotkeyGestureParser.TryParse(PauseHotkey, out var pause, out _) ||
            !HotkeyGestureParser.TryParse(StopHotkey, out var stop, out _))
        {
            StartHotkey = HotkeyGesture.StartDefault.ToString();
            ResumeHotkey = HotkeyGesture.ResumeDefault.ToString();
            PauseHotkey = HotkeyGesture.PauseDefault.ToString();
            StopHotkey = HotkeyGesture.StopDefault.ToString();
            start = HotkeyGesture.StartDefault;
            resume = HotkeyGesture.ResumeDefault;
            pause = HotkeyGesture.PauseDefault;
            stop = HotkeyGesture.StopDefault;
        }

        return new Dictionary<HotkeyCommand, HotkeyGesture>
        {
            [HotkeyCommand.StartOrResume] = start,
            [HotkeyCommand.Resume] = resume,
            [HotkeyCommand.Pause] = pause,
            [HotkeyCommand.EmergencyStop] = stop
        };
    }

    private void ApplyHotkeys()
    {
        if (!HotkeyGestureParser.TryParse(StartHotkey, out var start, out var error) ||
            !HotkeyGestureParser.TryParse(ResumeHotkey, out var resume, out error) ||
            !HotkeyGestureParser.TryParse(PauseHotkey, out var pause, out error) ||
            !HotkeyGestureParser.TryParse(StopHotkey, out var stop, out error))
        {
            HotkeyStatus = error;
            return;
        }

        var proposed = new Dictionary<HotkeyCommand, HotkeyGesture>
        {
            [HotkeyCommand.StartOrResume] = start,
            [HotkeyCommand.Resume] = resume,
            [HotkeyCommand.Pause] = pause,
            [HotkeyCommand.EmergencyStop] = stop
        };
        if (proposed.Values.Distinct().Count() != proposed.Count)
        {
            HotkeyStatus = "Choose a different shortcut for each action.";
            return;
        }
        if (!_hotkeyService.Register(proposed, out error))
        {
            if (HotkeysAvailable && !_hotkeyService.Register(_hotkeys, out _))
            {
                HotkeysAvailable = false;
                StatusText = "Global shortcuts unavailable. Check Settings.";
            }
            HotkeyStatus = error;
            return;
        }

        _hotkeys.Clear();
        foreach (var pair in proposed) _hotkeys[pair.Key] = pair.Value;
        _suppressHotkeyDirty = true;
        try
        {
            StartHotkey = start.ToString();
            ResumeHotkey = resume.ToString();
            PauseHotkey = pause.ToString();
            StopHotkey = stop.ToString();
        }
        finally
        {
            _suppressHotkeyDirty = false;
        }

        OnPropertyChanged(nameof(AppliedStartHotkey));
        OnPropertyChanged(nameof(AppliedResumeHotkey));
        OnPropertyChanged(nameof(AppliedPauseHotkey));
        OnPropertyChanged(nameof(AppliedStopHotkey));
        OnPropertyChanged(nameof(PauseKeys));
        OnPropertyChanged(nameof(StopKeys));
        OnPropertyChanged(nameof(StartInstruction));
        OnPropertyChanged(nameof(HotkeyChangesPending));
        if (!HotkeysAvailable) StatusText = "Write your draft, choose a pace, then start.";
        HotkeysAvailable = true;
        HotkeyStatus = "Shortcuts are active in every application.";
        SaveSettingsNow();
    }

    public bool EditingShortcuts { get; set; }
    public void ReportShortcut(string status) => HotkeyStatus = status;

    private void OnHotkeyCommand(object? sender, HotkeyCommand command) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed) return;
        if (EditingShortcuts && !HasLiveSession)
        {
            HotkeyStatus = $"Test received · {command}. No text sent.";
            return;
        }
        switch (command)
        {
            case HotkeyCommand.StartOrResume when !HasLiveSession && CharacterCount > 0 && !HasValidationMessage:
            case HotkeyCommand.Resume when !IsCountingDown && _controller.Snapshot.State == TypingSessionState.Paused:
                StartOrResume();
                break;
            case HotkeyCommand.Pause:
                if (IsCountingDown) CancelCountdown();
                else if (_controller.Snapshot.State == TypingSessionState.Paused) StartOrResume();
                else _controller.Pause();
                break;
            case HotkeyCommand.EmergencyStop: Stop(); break;
        }
    });

    private int _refreshPosted;

    private void OnSnapshotChanged(object? sender, SessionSnapshot snapshot)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdateSnapshot(snapshot);
            return;
        }

        // A busy dispatcher needs only the latest progress, never a backlog of keys.
        if (Interlocked.Exchange(ref _refreshPosted, 1) != 0) return;
        Dispatcher.UIThread.Post(RefreshLatestSnapshot);
    }

    private void RefreshLatestSnapshot()
    {
        Interlocked.Exchange(ref _refreshPosted, 0);
        if (_disposed || IsCountingDown) return;
        if (_controller.TryReadSnapshot() is { } latest) UpdateSnapshot(latest);
        else if (Interlocked.Exchange(ref _refreshPosted, 1) == 0)
            DispatcherTimer.RunOnce(RefreshLatestSnapshot, TimeSpan.FromMilliseconds(16));
    }

    private void UpdateSnapshot(SessionSnapshot snapshot)
    {
        if (_disposed) return;
        if (snapshot.State == TypingSessionState.Preparing && _sessionFingerprint is not null)
            ClearRecovery();
        TrackRecovery(snapshot);
        if (snapshot.State != _lastLoggedState)
        {
            if (!PrivateSession) DiagnosticLog.WriteSession(snapshot);
            _lastLoggedState = snapshot.State;
            CheckAfterSession(snapshot);
        }
        ProgressText = $"{snapshot.CompletedTextElements:N0} of {snapshot.TotalTextElements:N0} characters";
        ProgressPercent = snapshot.TotalTextElements == 0 ? 0 : snapshot.CompletedTextElements * 100d / snapshot.TotalTextElements;
        ElapsedText = FormatDuration(snapshot.ActiveElapsed);
        RemainingText = CountdownText(snapshot.Remaining);
        if (_sessionState == TypingSessionState.Typing && snapshot.State == TypingSessionState.Typing &&
            !IsCountingDown && !IsEditable) return;

        if (snapshot.State == TypingSessionState.Paused && _sessionState != snapshot.State) _pauseCount++;
        StatusText = snapshot.State switch
        {
            TypingSessionState.Idle => "Write your draft, choose a pace, then start.",
            TypingSessionState.Completed => $"Typing finished · {snapshot.CompletedTextElements:N0} recorded as sent · {ElapsedText} · {_pauseCount} pauses · {snapshot.TargetName}",
            TypingSessionState.Paused when snapshot.PauseReason == PauseReason.FocusChanged => "Paused because focus changed. Your place is saved.",
            TypingSessionState.Paused when snapshot.PauseReason == PauseReason.UnexpectedPhysicalInput => "Paused after keyboard or mouse input. Your place is saved.",
            TypingSessionState.Paused when snapshot.PauseReason == PauseReason.UserRequested => "Paused. Resume when you are ready.",
            _ => snapshot.StatusMessage
        };
        _sessionState = snapshot.State;
        OnPropertyChanged(nameof(IsTyping));
        StateLabel = snapshot.State switch
        {
            TypingSessionState.Idle => "Ready",
            TypingSessionState.Completed => "Finished",
            TypingSessionState.Faulted => "Needs attention",
            _ => snapshot.State.ToString()
        };
        OnPropertyChanged(nameof(StateBrush));
        TargetText = snapshot.TotalTextElements == 0 ? "Choose a destination when you start" : snapshot.TargetName;
        if (IsTyping) _remainingTimer.Start();
        else _remainingTimer.Stop();
        IsEditable = !IsCountingDown && snapshot.State is not (TypingSessionState.Preparing or TypingSessionState.Typing or TypingSessionState.Paused);
        UndoDraftCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(HasLiveSession));
        OnPropertyChanged(nameof(HasStatusDetail));
        PauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
        UseRemainderCommand.RaiseCanExecuteChanged();
        ApplyHotkeysCommand.RaiseCanExecuteChanged();
        ClearTextCommand.RaiseCanExecuteChanged();
        RefreshWorkflowCommands();
    }

    private void RecalculateTextMetrics()
    {
        DurationFeedback = "";
        var text = SourceText.AsSpan();
        var words = 0;
        var lines = text.IsEmpty ? 0 : 1;
        var inWord = false;
        var tabs = false;
        var crlf = 0;
        List<int>? invalid = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') { i++; crlf++; }
                c = '\n';
            }
            if (c == '\n') lines++;
            else if (c == '\t') tabs = true;
            else if (char.IsControl(c) && (invalid?.Count ?? 0) < 5)
                (invalid ??= []).Add(i + 1 - crlf);
            var word = !char.IsWhiteSpace(c);
            if (word && !inWord) words++;
            inWord = word;
        }
        // CRLF is one grapheme. For non-ASCII drafts count clusters without allocating substrings.
        var count = text.Length - crlf;
        if (!System.Text.Ascii.IsValid(text))
        {
            count = 0;
            while (!text.IsEmpty)
            {
                text = text[System.Globalization.StringInfo.GetNextTextElementLength(text)..];
                count++;
            }
        }
        _planSeed = Random.Shared.Next();
        Array.Clear(_pauseCounts);
        foreach (var boundary in SentencePauses.Boundaries(SourceText, _planSeed))
            _pauseCounts[boundary.Roll + 1]++;
        for (var i = 1; i <= 100; i++) _pauseCounts[i] += _pauseCounts[i - 1];
        CharacterCount = count;
        LineCount = lines;
        OnPropertyChanged(nameof(LinesLabel));
        ConventionalWordCount = (count + 4) / 5;
        WordCount = words;
        HasTabs = tabs;
        OnPropertyChanged(nameof(ShowKeyWarning));
        OnPropertyChanged(nameof(KeyWarning));
        ValidationMessage = invalid is null ? string.Empty : $"Unsupported control character at position {string.Join(", ", invalid)}.";
        OnPropertyChanged(nameof(HasValidationMessage));
        RecalculateEstimate();
    }

    private void RecalculateEstimate()
    {
        var duration = TimeSpan.FromMilliseconds(CharacterCount * (UseExactInterval ? ExactIntervalMs : 12000d / Math.Max(WordsPerMinute, 1)));
        EstimatedDuration = CountdownText(duration + TimeSpan.FromMilliseconds((double)_pauseCounts[SentencePauseChance] * SentencePauseMs));
    }

    private void UseUnsentRemainder()
    {
        if (HasRecovery) { RecoverRemaining(); return; }
        var remainder = _controller.GetUnsentRemainder();
        if (remainder.Length == 0) return;
        _controller.Reset();
        ReplaceDraft(remainder, "Undo recovery");
        StatusText = "The editor now contains only the unsent remainder.";
    }

    private void QueueDraftSave()
    {
        if (!PersistDraft) return;
        _draftDebounce?.Cancel();
        _draftDebounce?.Dispose();
        _draftDebounce = new CancellationTokenSource();
        var token = _draftDebounce.Token;
        var draft = SourceText;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(500, token).ConfigureAwait(false);
                _settingsService.SaveDraft(draft, token);
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private void MarkHotkeysPending()
    {
        if (!_suppressHotkeyDirty)
        {
            OnPropertyChanged(nameof(HotkeyChangesPending));
            HotkeyStatus = "Shortcut changes are not active until you apply them.";
        }
    }

    private void QueueSettingsSave()
    {
        _settingsDebounce?.Cancel();
        _settingsDebounce?.Dispose();
        _settingsDebounce = new CancellationTokenSource();
        var token = _settingsDebounce.Token;
        var revision = Interlocked.Increment(ref _settingsRevision);
        var snapshot = CreateSettingsSnapshot();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(300, token).ConfigureAwait(false);
                if (revision == Volatile.Read(ref _settingsRevision))
                {
                    _settingsService.Save(snapshot, token);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private void SaveSettingsNow()
    {
        _settingsDebounce?.Cancel();
        Interlocked.Increment(ref _settingsRevision);
        _settingsService.Save(CreateSettingsSnapshot());
    }

    private AppSettings CreateSettingsSnapshot() => new()
    {
        UseExactInterval = UseExactInterval,
        ExactIntervalMs = ExactIntervalMs,
        WordsPerMinute = WordsPerMinute,
        StartDelaySeconds = StartDelaySeconds,
        LastCustomDelaySeconds = _lastCustomDelay,
        UseCustomStartDelay = !InvalidDelay && IsCustomDelay,
        TimingMode = TimingMode,
        CorrectionPercent = CorrectionPercent,
        WpmVariabilityPercent = WpmVariabilityPercent,
        SentencePauseMs = SentencePauseMs,
        SentencePauseChance = SentencePauseChance,
        NotifyOnCompletion = NotifyOnCompletion,
        HideKeyWarnings = HideKeyWarnings,
        AutomaticChecks = AutomaticChecks,
        WelcomeSeen = true,
        StrictProtection = StrictProtection, KeepSpeed = KeepSpeed, EditorSize = EditorSize,
        FloatingControls = FloatingControls,
        SoundsEnabled = SoundsEnabled,
        AutosaveDraft = AutosaveDraft,
        MinimizeToTray = MinimizeToTray,
        Appearance = Appearance,
        StartHotkey = AppliedGesture(HotkeyCommand.StartOrResume, HotkeyGesture.StartDefault).ToString(),
        ResumeHotkey = AppliedResumeHotkey,
        PauseHotkey = AppliedGesture(HotkeyCommand.Pause, HotkeyGesture.PauseDefault).ToString(),
        StopHotkey = AppliedGesture(HotkeyCommand.EmergencyStop, HotkeyGesture.StopDefault).ToString()
    };

    private HotkeyGesture AppliedGesture(HotkeyCommand command, HotkeyGesture fallback) =>
        _hotkeys.TryGetValue(command, out var gesture) ? gesture : fallback;

    private static string CountdownText(TimeSpan time) => FormatDuration(TimeSpan.FromSeconds(Math.Ceiling(time.TotalSeconds)));

    private static string FormatDuration(TimeSpan duration) => duration.TotalHours >= 1
        ? $"{(long)duration.TotalHours}:{duration:mm\\:ss}"
        : duration.ToString("mm\\:ss", CultureInfo.InvariantCulture);
}
