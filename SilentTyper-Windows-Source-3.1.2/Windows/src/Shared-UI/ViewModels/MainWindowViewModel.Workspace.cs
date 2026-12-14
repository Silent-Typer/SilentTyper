using Avalonia.Styling;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private string _activeView = "Draft";
    private string _appearance = "Light";
    private string? _draftBeforeChange;
    private string? _undoExpectedDraft;
    private string _draftUndoLabel = "Undo clear";

    public RelayCommand ShowDraftCommand { get; private set; } = null!;
    public RelayCommand ShowSettingsCommand { get; private set; } = null!;
    public RelayCommand ShowHelpCommand { get; private set; } = null!;
    public RelayCommand UndoDraftCommand { get; private set; } = null!;
    public IReadOnlyList<string> AppearanceOptions { get; } = ["Light", "Dark", "System"];
    public bool IsDraftView => _activeView == "Draft";
    public bool IsSettingsView => _activeView == "Settings";
    public bool IsHelpView => _activeView == "Help";
    public bool IsDraftEmpty => CharacterCount == 0;
    public bool CanUndoDraftChange => _draftBeforeChange is not null && SourceText == _undoExpectedDraft;
    public string DraftUndoLabel => _draftUndoLabel;
    public string DraftStorageLabel => AutosaveDraft ? "Restored on launch" : "Draft restoration off";
    public string Appearance
    {
        get => _appearance;
        set
        {
            if (!AppearanceOptions.Contains(value) || !SetProperty(ref _appearance, value)) return;
            OnPropertyChanged(nameof(SelectedThemeVariant));
            QueueSettingsSave();
        }
    }
    public ThemeVariant SelectedThemeVariant => Appearance switch
    {
        "Dark" => ThemeVariant.Dark,
        "System" => ThemeVariant.Default,
        _ => ThemeVariant.Light
    };
    public string SessionHeading => IsCountingDown ? $"Starting in {CountdownSeconds} seconds" : _sessionState switch
    {
        TypingSessionState.Typing => "Typing in progress",
        TypingSessionState.Paused => "Your place is saved",
        TypingSessionState.Completed => "Draft delivered",
        TypingSessionState.Stopped => "Session stopped",
        TypingSessionState.Faulted => "Let’s check the destination",
        TypingSessionState.Preparing => "Getting ready",
        _ => CharacterCount == 0 ? "Ready when you are" : "Ready to type"
    };
    public string SessionDescription => HasSessionProgress
        ? TargetText
        : "Choose a destination after you start.";

    private void InitializeWorkspace()
    {
        ShowDraftCommand = new RelayCommand(() => SetActiveView("Draft"));
        ShowSettingsCommand = new RelayCommand(() => SetActiveView("Settings"));
        ShowHelpCommand = new RelayCommand(() => SetActiveView("Settings"));
        InitializePermissions();
        UndoDraftCommand = new RelayCommand(() =>
        {
            var draft = _draftBeforeChange;
            _draftBeforeChange = null;
            if (draft is not null) SourceText = draft;
            NotifyDraftUndo();
        }, () => IsEditable && CanUndoDraftChange);
    }

    private void SetActiveView(string view)
    {
        _activeView = view;
        OnPropertyChanged(nameof(IsDraftView));
        OnPropertyChanged(nameof(IsSettingsView));
        OnPropertyChanged(nameof(IsHelpView));
    }

    private void ClearDraft() => ReplaceDraft(string.Empty, "Undo clear");

    public void ImportDraft(string text) => ReplaceDraft(text, "Undo import");

    private void ReplaceDraft(string text, string undoLabel)
    {
        if (!IsEditable || SourceText == text) return;
        var previous = SourceText;
        SourceText = text;
        _draftBeforeChange = previous;
        _undoExpectedDraft = text;
        _draftUndoLabel = undoLabel;
        NotifyDraftUndo();
    }

    private void NotifyDraftUndo()
    {
        OnPropertyChanged(nameof(CanUndoDraftChange));
        OnPropertyChanged(nameof(DraftUndoLabel));
        UndoDraftCommand?.RaiseCanExecuteChanged();
    }

    public void ReportFileError(string message) => StatusText = message;

    // ---- Operating-system permission (macOS Accessibility) ----
    private Avalonia.Threading.DispatcherTimer? _permissionTimer;
    private bool _needsPermission;

    public RelayCommand GrantPermissionCommand { get; private set; } = null!;
    public RelayCommand ResetPermissionCommand { get; private set; } = null!;
    public bool NeedsPermission
    {
        get => _needsPermission;
        private set
        {
            if (!SetProperty(ref _needsPermission, value)) return;
            OnPropertyChanged(nameof(PermissionSummary));
            RefreshWorkflowCommands();
        }
    }

    public bool IsMac => OperatingSystem.IsMacOS();
    public string PermissionSummary => NeedsPermission
        ? "Accessibility is not granted yet."
        : "Accessibility is granted. Reset only if typing stops working after an update.";

    private bool CheckTypingPermission()
    {
        NeedsPermission = !_permissions.HasRequiredPermissions;
        if (!NeedsPermission) return true;
        if (IsCountingDown) CancelCountdown();
        StatusText = "Typing blocked. Open System Settings > Privacy & Security > Accessibility and enable SilentTyper.";
        return false;
    }

    private void InitializePermissions()
    {
        GrantPermissionCommand = new RelayCommand(() =>
        {
            _permissions.RequestPermissions();
            StatusText = "In System Settings, switch SilentTyper on. This banner disappears by itself once it works.";
        });
        ResetPermissionCommand = new RelayCommand(() =>
        {
            _permissions.ResetPermissions();
            StatusText = "Check Accessibility for this copy of SilentTyper. Enable it and reopen if needed.";
        });
        _needsPermission = !_permissions.HasRequiredPermissions;
        if (!IsMac && !_needsPermission) return;

        // Re-check every second so the app starts working the moment access is
        // granted - no restart needed.
        _permissionTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _permissionTimer.Tick += (_, _) =>
        {
            var missing = !_permissions.HasRequiredPermissions;
            if (missing == NeedsPermission) return;
            if (missing)
            {
                CheckTypingPermission();
                return;
            }
            NeedsPermission = false;
            if (IsEditable) StatusText = "Permission granted. You're ready to type.";
        };
        _permissionTimer.Start();
    }
}
