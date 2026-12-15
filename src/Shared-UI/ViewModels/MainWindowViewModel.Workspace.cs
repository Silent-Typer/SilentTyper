using Avalonia.Styling;
using SilentTyper.App.Services;
#if MACOS
using MacAccess = SilentTyper.Platform.MacOS.MacOSPermissionService;
#endif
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
    public string DraftStorageLabel => PrivateSession ? "Private" : AutosaveDraft ? "Local save on" : "";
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
        TypingSessionState.Completed => "Typing finished",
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
    public RelayCommand RevealAppCommand { get; private set; } = null!;
    public bool NeedsPermission
    {
        get => _needsPermission;
        private set
        {
            if (!SetProperty(ref _needsPermission, value)) return;
            OnPropertyChanged(nameof(AccessHeading));
            RefreshWorkflowCommands();
        }
    }

    public string AccessHeading => NeedsPermission ? "Typing access needed" : "Typing access granted";
    public bool IsMac => OperatingSystem.IsMacOS();
    public RelayCommand CheckPermissionCommand { get; private set; } = null!;
#if MACOS
    public string LocationWarning => $"Running outside {MacAccess.InstallPath}. Quit and open the installed copy before granting access.";
    public bool OfferRestart => !UnexpectedLocation && _lastAccess is (MacAccess.Access.PostingDenied or MacAccess.Access.PostingOnly);
    public bool UnexpectedLocation => _permissions is MacAccess && MacAccess.RunningBundle != MacAccess.InstallPath;
    public string RunningCopy => MacAccess.RunningBundle ?? Environment.ProcessPath ?? "Unknown location";
#else
    public string LocationWarning => "";
    public bool OfferRestart => false;
    public bool UnexpectedLocation => false;
    public string RunningCopy => "";
#endif

    public string PermissionDetail { get; private set; } = "Enable SilentTyper under Privacy & Security > Accessibility.";

    internal bool RefreshPermissions()
    {
        if (_disposed) return false;
        bool missing;
#if MACOS
        if (_permissions is MacAccess)
        {
            var access = MacAccess.CheckAccess();
            missing = access != MacAccess.Access.Granted;
            if (_lastAccess != access)
            {
                _lastAccess = access;
                DiagnosticLog.Write($"Running copy={(UnexpectedLocation ? "other" : "Applications")} access={access}");
                PermissionDetail = MacAccess.Describe(access);
                if (IsEditable && missing) StatusText = PermissionDetail;
                OnPropertyChanged(nameof(PermissionDetail));
                OnPropertyChanged(nameof(OfferRestart));
            }
        }
        else
#endif
            missing = !_permissions.HasRequiredPermissions;

        var changed = NeedsPermission != missing;
        NeedsPermission = missing;
        if (missing && IsCountingDown) CancelCountdown();
        if (changed && missing && _controller.Snapshot.State == TypingSessionState.Typing)
            {
                _controller.Pause(PauseReason.InjectionFailed);
                StatusText = PermissionDetail;
            }
        if (changed && IsEditable) StatusText = missing ? PermissionDetail : "Permission granted. You're ready to type.";
        return !missing;
    }

#if MACOS
    private MacAccess.Access? _lastAccess;
#endif

    private bool CheckTypingPermission()
    {
        if (RefreshPermissions()) return true;
        StatusText = "Typing blocked. " + PermissionDetail;
        return false;
    }

    private void InitializePermissions()
    {
        GrantPermissionCommand = new RelayCommand(() =>
        {
            _permissions.RequestPermissions();
            RefreshPermissions();
        });
        CheckPermissionCommand = new RelayCommand(() =>
        {
            if (IsEditable) StatusText = RefreshPermissions() ? "Permission granted." : PermissionDetail;
            else RefreshPermissions();
        });
        RevealAppCommand = new RelayCommand(() =>
        {
#if MACOS
            if (!MacAccess.Reveal()) StatusText = "Couldn’t open Finder. Check the path in Diagnostics.";
#endif
        });
        RefreshPermissions();
        if (!IsMac && !NeedsPermission) return;
        _permissionTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _permissionTimer.Tick += (_, _) =>
        {
            var granted = RefreshPermissions();
            var interval = TimeSpan.FromSeconds(granted && IsEditable ? 10 : 2);
            if (_permissionTimer.Interval != interval) _permissionTimer.Interval = interval;
        };
        _permissionTimer.Start();
    }
}
