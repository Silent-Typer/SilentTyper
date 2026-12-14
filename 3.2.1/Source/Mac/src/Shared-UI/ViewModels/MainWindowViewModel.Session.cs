using SilentTyper.Core;
using SilentTyper.App.Services;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private readonly IForegroundTargetService _targets;
    private bool _strictProtection, _keepSpeed, _float, _private;
    private int _editorSize, _pauseCount;
    private string? _selection;
    private string _sessionText = "";
    private TypingProfile? _activeProfile;
    private string _lastPreset = "Natural";
#if MACOS
    private TargetDescriptor? _candidate;
    private double _lastPeek;
#endif
    public string Destination { get; private set; } = "";
    public bool LockDestination { get; set; }
    public string StartLabel => InvalidDelay ? "Set delay" : $"Start in {FormatDelay(StartDelaySeconds)}s";
    public string CancelHint => HotkeysAvailable ? $"{DisplayKeys(AppliedStopHotkey)} cancels" : "Cancel in SilentTyper only";
    public string StyleLabel => _activeProfile is not { } p ? SelectedPreset :
        p.Name + (p.Options == CurrentTypingOptions() && p.DelaySeconds == StartDelaySeconds ? "" : " •");
    private bool _hideWarnings;
    public bool HideKeyWarnings
    {
        get => _hideWarnings;
        set
        {
            if (!SetProperty(ref _hideWarnings, value)) return;
            OnPropertyChanged(nameof(ShowKeyWarning));
            QueueSettingsSave();
        }
    }
    private bool _notify;
    public bool NotifyOnCompletion
    {
        get => _notify;
        set
        {
            if (!SetProperty(ref _notify, value)) return;
            QueueSettingsSave();
#if MACOS
            if (value) SilentTyper.Platform.MacOS.SessionPanel.RequestNotifications();
#endif
        }
    }
    public bool FloatingControls { get => _float; set { if (SetProperty(ref _float, value)) QueueSettingsSave(); } }
    public bool StrictProtection { get => _strictProtection; set { if (SetProperty(ref _strictProtection, value)) QueueSettingsSave(); } }
    public bool KeepSpeed { get => _keepSpeed; set { if (SetProperty(ref _keepSpeed, value)) QueueSettingsSave(); } }
    public int EditorSize { get => _editorSize; set { if (SetProperty(ref _editorSize, Math.Clamp(value, 13, 32))) QueueSettingsSave(); } }
    private bool PersistDraft => AutosaveDraft && !PrivateSession;
    public bool PrivateSession
    {
        get => _private;
        set
        {
            if (!IsEditable || !SetProperty(ref _private, value)) return;
            _draftDebounce?.Cancel();
            OnPropertyChanged(nameof(DraftStorageLabel));
            if (!value) QueueDraftSave();
        }
    }
    public void ResetPreset()
    {
        if (_activeProfile is { } p) { SelectedProfile = p; ApplyProfile(); return; }
        SelectedPreset = _lastPreset;
        WordsPerMinute = TypingPreset.All.First(p => p.Name == _lastPreset).Options.WordsPerMinute;
    }
    private bool SafetyReady()
    {
        if (HotkeysAvailable || !StrictProtection) return true;
        StatusText = "Global Stop unavailable. Resolve the shortcut conflict in Settings.";
        return false;
    }
    private bool AllowUnprotectedAttempt { get; set; }
    private bool _guardUnavailable;
    public bool GuardUnavailable { get => _guardUnavailable; private set => SetProperty(ref _guardUnavailable, value); }
    public void RetryWithoutGuard()
    {
        if (!GuardUnavailable || StrictProtection || !HotkeysAvailable || InvalidDelay || HasValidationMessage) return;
        AllowUnprotectedAttempt = true;
        HandlePrimaryAction();
        if (!IsCountingDown) AllowUnprotectedAttempt = false;
    }

    public bool CanConfirmField
    {
        get
        {
#if MACOS
            return _targets is SilentTyper.Platform.MacOS.MacOSForegroundTargetService { CanConfirm: true };
#else
            return false;
#endif
        }
    }
    public void ConfirmField()
    {
#if MACOS
        if (CanConfirmField && IsEditable && SafetyReady() && !InvalidDelay && !HasValidationMessage)
        {
            ((SilentTyper.Platform.MacOS.MacOSForegroundTargetService)_targets).ConfirmNext = true;
            HandlePrimaryAction();
        }
#endif
    }
    public void TypeSelection(string selection)
    {
        if (!IsEditable || HasRecovery || selection.Length == 0 || !SourceText.Contains(selection)) return;
        _selection = selection;
        HandlePrimaryAction();
        if (!IsCountingDown) _selection = null;
    }
}
