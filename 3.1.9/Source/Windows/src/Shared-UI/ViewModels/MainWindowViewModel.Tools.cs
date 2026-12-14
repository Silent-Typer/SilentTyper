using System.Globalization;
using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private const string ProfileFile = "profiles.json";
    private const string RecoveryFile = "recovery.json";
    private string _profileName = "";
    private string _profileMessage = "";
    private TypingProfile? _selectedProfile;
    private bool _confirmDelete;
    private string _diagnostics = "";
    private string? _sessionFingerprint;
    private int _checkpoint;
    private int _recoveryOffset;

    public IReadOnlyList<TypingProfile> Profiles { get; private set; } = [];
    public string ProfileName
    {
        get => _profileName;
        set { if (SetProperty(ref _profileName, value ?? "")) ProfileMessage = ""; }
    }
    public string ProfileMessage { get => _profileMessage; private set => SetProperty(ref _profileMessage, value); }
    public string Diagnostics { get => _diagnostics; private set => SetProperty(ref _diagnostics, value); }
    public bool HasProfile => SelectedProfile is not null;
    public string ProfileSummary => SelectedProfile?.Description ?? "Select a saved profile to apply or update it.";
    public string DeleteLabel => _confirmDelete ? "Confirm delete" : "Delete";
    public TypingProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (!SetProperty(ref _selectedProfile, value)) return;
            ResetProfileAction();
            OnPropertyChanged(nameof(HasProfile));
            OnPropertyChanged(nameof(ProfileSummary));
        }
    }

    public void ResetProfileAction()
    {
        _confirmDelete = false;
        OnPropertyChanged(nameof(DeleteLabel));
        ProfileMessage = "";
    }

    private static bool ValidProfile(TypingProfile? profile)
    {
        if (profile?.Options is null || string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 40 ||
            profile.IntervalMs is < 12 or > 60000 || !ValidDelay(profile.DelaySeconds)) return false;
        try { profile.Options.Validate(); return true; }
        catch (ArgumentException) { return false; }
    }

    private void LoadWorkspace()
    {
        Profiles = (_settingsService.ReadLocal<TypingProfile[]>(ProfileFile) ?? [])
            .Where(ValidProfile).DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        SelectedProfile = Profiles.FirstOrDefault();
        var point = _settingsService.ReadLocal<RecoveryPoint>(RecoveryFile);
        if (point is null) return;
        if (AutosaveDraft && point.Completed > 0 && point.Completed < CharacterCount &&
            point.Fingerprint == RecoveryPoint.Identify(SourceText))
            _recoveryOffset = point.Completed;
        else ClearRecovery();
    }

    public void SaveProfile(bool update)
    {
        if (!IsEditable || (update && !HasProfile)) return;
        ResetProfileAction();
        var name = update ? SelectedProfile!.Name : ProfileName.Trim();
        if (name.Length is 0 or > 40 || name.Any(char.IsControl))
        {
            ProfileMessage = "Enter a name with 1 to 40 characters.";
            return;
        }
        if (!update && Profiles.Any(p => StringComparer.OrdinalIgnoreCase.Equals(p.Name, name)))
        {
            ProfileMessage = "Name already used. Select the profile and choose Update.";
            return;
        }
        if (InvalidDelay) { ProfileMessage = "Choose a valid delay in Typing time first."; return; }
        var profile = new TypingProfile(name, CurrentTypingOptions(), ExactIntervalMs, StartDelaySeconds, IsCustomDelay);
        var next = update ? Profiles.Select(p => p == SelectedProfile ? profile : p) : Profiles.Append(profile);
        if (!StoreProfiles(next.ToArray(), profile)) return;
        ProfileName = "";
        ProfileMessage = update ? "Updated with current settings." : "Profile saved on this device.";
    }

    private bool StoreProfiles(TypingProfile[] profiles, TypingProfile? selected)
    {
        if (!_settingsService.WriteLocal(ProfileFile, profiles))
        {
            ProfileMessage = "Could not save profiles. Check local storage.";
            return false;
        }
        Profiles = profiles;
        OnPropertyChanged(nameof(Profiles));
        SelectedProfile = selected;
        return true;
    }

    public void DeleteProfile()
    {
        if (!IsEditable || SelectedProfile is null) return;
        if (!_confirmDelete)
        {
            _confirmDelete = true;
            OnPropertyChanged(nameof(DeleteLabel));
            ProfileMessage = "Delete the selected profile from this device?";
            return;
        }
        ResetProfileAction();
        var next = Profiles.Where(p => p != SelectedProfile).ToArray();
        if (StoreProfiles(next, next.FirstOrDefault())) ProfileMessage = "Profile deleted.";
    }

    public void ApplyProfile()
    {
        if (!IsEditable || SelectedProfile is not { } profile) return;
        ResetProfileAction();
        var options = profile.Options;
        WordsPerMinute = options.WordsPerMinute;
        TimingMode = options.Mode;
        CorrectionPercent = options.CorrectionPercent;
        WpmVariabilityPercent = options.WpmVariabilityPercent;
        SentencePauseMs = options.SentencePauseMs;
        SentencePauseChance = options.SentencePauseChance;
        ExactIntervalMs = options.ExactIntervalMs ?? profile.IntervalMs;
        UseExactInterval = options.ExactIntervalMs.HasValue;
        if (profile.UseCustomStartDelay) SetCustomSeconds(profile.DelaySeconds);
        else StartDelaySeconds = profile.DelaySeconds;
        ProfileMessage = $"Applied {profile.Name}.";
    }

    public void RunDiagnostics()
    {
        if (!IsEditable) return;
        var allowed = RefreshPermissions();
        var access = IsMac ? (allowed ? "Accessibility and posting enabled" : PermissionDetail) :
            "Windows may block elevated destinations.";
        var keys = HotkeysAvailable ? $"Shortcuts registered · Start {AppliedStartHotkey}" : HotkeyStatus;
        string events;
        try
        {
#if MACOS
            var ok = SilentTyper.Platform.MacOS.MacOSInputInjector.CheckEventCreation();
#else
            var ok = SilentTyper.Platform.Windows.WindowsInputInjector.CheckEventCreation();
#endif
            events = ok ? "Keyboard event creation passed" : "Keyboard event creation failed";
        }
        catch (Exception error)
        {
            DiagnosticLog.Write("Keyboard check failed", error);
            events = "Keyboard check unavailable";
        }
        var version = typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(3);
        Diagnostics = $"SilentTyper {version}  ·  {(IsMac ? "macOS" : "Windows")}\n\n{access}\n\n{keys}\n\n{events}";
    }

    public bool HasRecovery => _recoveryOffset > 0;
    public bool CanOpenCountdown => !IsDraftEmpty && !HasRecovery;
    public string RecoveryMessage => $"Interrupted session · {_recoveryOffset:N0} of {CharacterCount:N0} characters recorded";
    public void RecoverRemaining()
    {
        if (!IsEditable || !HasRecovery) return;
        var offsets = StringInfo.ParseCombiningCharacters(SourceText);
        if (_recoveryOffset < offsets.Length) ReplaceDraft(SourceText[offsets[_recoveryOffset]..], "Undo recovery");
    }

    public void ClearRecovery()
    {
        _sessionFingerprint = null;
        _checkpoint = _recoveryOffset = 0;
        _settingsService.SaveProgress(null, immediately: true);
        OnPropertyChanged(nameof(HasRecovery));
        OnPropertyChanged(nameof(CanOpenCountdown));
    }

    private void TrackRecovery(SessionSnapshot snapshot)
    {
        if (!AutosaveDraft) return;
        if (snapshot.State is TypingSessionState.Completed or TypingSessionState.Stopped)
        {
            if (_sessionFingerprint is not null || HasRecovery) ClearRecovery();
            return;
        }
        if (snapshot.State is not (TypingSessionState.Typing or TypingSessionState.Paused or TypingSessionState.Faulted)) return;
        var flush = snapshot.State != TypingSessionState.Typing;
        if (snapshot.CompletedTextElements == 0 || snapshot.CompletedTextElements >= snapshot.TotalTextElements ||
            (!flush && snapshot.CompletedTextElements <= _checkpoint)) return;
        // Keep only a draft fingerprint and grapheme offset. Never duplicate the draft.
        _sessionFingerprint ??= RecoveryPoint.Identify(SourceText);
        if (_checkpoint == 0)
        {
            _draftDebounce?.Cancel();
            _settingsService.SaveDraft(SourceText);
        }
        _checkpoint = snapshot.CompletedTextElements;
        _settingsService.SaveProgress(new RecoveryPoint(_sessionFingerprint, _checkpoint), immediately: flush);
    }
}
