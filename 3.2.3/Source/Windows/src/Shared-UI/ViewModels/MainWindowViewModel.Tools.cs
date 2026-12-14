using System.Globalization;
using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    internal sealed record EditorPosition(string Fingerprint, int Caret, double Scroll);
    internal EditorPosition? RestoredPosition
    {
        get
        {
            if (!PersistDraft) return null;
            var position = _settingsService.ReadLocal<EditorPosition>("position.json");
            return position?.Fingerprint == RecoveryPoint.Identify(SourceText) ? position : null;
        }
    }
    internal void RememberPosition(int caret, double scroll)
    {
        if (PersistDraft && double.IsFinite(scroll))
            _settingsService.WriteLocal("position.json", new EditorPosition(RecoveryPoint.Identify(SourceText), caret, scroll));
    }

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
        var original = point.Original ?? SourceText;
        var count = point.Original == null ? CharacterCount : StringInfo.ParseCombiningCharacters(original).Length;
        if (AutosaveDraft && point.Completed >= 0 && point.Completed < count &&
            point.Fingerprint == RecoveryPoint.Identify(original))
        {
            _sessionText = original;
            SetRecovery(original, point.Completed);
            _savedOriginal = point.Original != null;
        }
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
        var profile = new TypingProfile(name, CurrentTypingOptions(), ExactIntervalMs, StartDelaySeconds, IsCustomDelay, update && SelectedProfile!.Favorite);
        var next = update ? Profiles.Select(p => p == SelectedProfile ? profile : p) : Profiles.Append(profile);
        if (!StoreProfiles(next.ToArray(), profile)) return;
        _activeProfile = profile;
        OnPropertyChanged(nameof(StyleLabel));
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
        if (_activeProfile != null && !profiles.Contains(_activeProfile)) _activeProfile = null;
        Profiles = profiles.OrderByDescending(p => p.Favorite).ToArray();
        OnPropertyChanged(nameof(StyleLabel));
        OnPropertyChanged(nameof(Favorites));
        OnPropertyChanged(nameof(Profiles));
        SelectedProfile = selected;
        return true;
    }

    public IEnumerable<TypingProfile> Favorites => Profiles.Where(p => p.Favorite);
    public void ChangeProfile(string action)
    {
        if (!IsEditable || SelectedProfile is not { } current) return;
        var next = action == "Favorite" ? current with { Favorite = !current.Favorite } :
            current with { Name = ProfileName.Trim() };
        if (!ValidProfile(next) || next.Name.Any(char.IsControl) ||
            Profiles.Any(p => p != current && string.Equals(p.Name, next.Name, StringComparison.OrdinalIgnoreCase)) ||
            (action == "Duplicate" && next.Name.Equals(current.Name, StringComparison.OrdinalIgnoreCase)))
        {
            ProfileMessage = "Enter a unique new profile name above.";
            return;
        }
        var items = action == "Duplicate" ? Profiles.Append(next) : Profiles.Select(p => p == current ? next : p);
        var active = _activeProfile == current;
        if (!StoreProfiles(items.ToArray(), next)) return;
        if (active && action != "Duplicate") _activeProfile = next;
        OnPropertyChanged(nameof(StyleLabel));
        ProfileName = "";
        ResetProfileAction();
    }

    public string ExportProfile() => System.Text.Json.JsonSerializer.Serialize(
        SelectedProfile is { } p ? p with { Name = "Imported", Favorite = false } : null);

    public void ImportProfile(string json)
    {
        if (!IsEditable) return;
        TypingProfile? profile = null;
        try { if (json.Length <= 16384) profile = System.Text.Json.JsonSerializer.Deserialize<TypingProfile>(json); }
        catch (System.Text.Json.JsonException) { }
        if (profile == null || !ValidProfile(profile))
        {
            ProfileMessage = "Invalid profile configuration.";
            return;
        }
        var name = "Imported";
        for (var i = 2; Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); i++)
            name = $"Imported {i}";
        profile = profile with { Name = name, Favorite = false };
        if (StoreProfiles(Profiles.Append(profile).ToArray(), profile)) ProfileMessage = "Imported. Use Rename to choose a name.";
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
        _activeProfile = profile;
        OnPropertyChanged(nameof(StyleLabel));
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

    private bool _savedOriginal;
    private string? _original;
    private int[] _offsets = [];
    public bool HasRecovery => _original != null;
    public bool CanOpenCountdown => !IsDraftEmpty && !HasRecovery;
    public int RecoveryLimit => Math.Max(0, _offsets.Length - 1);
    public int RecoveryOffset
    {
        get => _recoveryOffset;
        set
        {
            _recoveryOffset = Math.Clamp(value, 0, RecoveryLimit);
            OnPropertyChanged(nameof(RecoveryOffset));
            OnPropertyChanged(nameof(RecoveryMessage));
            OnPropertyChanged(nameof(BeforeBoundary));
            OnPropertyChanged(nameof(AfterBoundary));
        }
    }
    public string RecoveryMessage => $"{_checkpoint:N0} recorded  ·  {_offsets.Length - RecoveryOffset:N0} remaining";
    private int Index(int i) => i >= _offsets.Length ? _original!.Length : _offsets[i];
    public string OriginalDraft => _original ?? SourceText;
    public string RemainingDraft => _original?[Index(RecoveryOffset)..] ?? "";
    // Show line breaks and tabs without changing the text that will be recovered.
    private string RecoveryExcerpt(int start, int end) => _original is null ? "" :
        _original[Index(start)..Index(end)].Replace("\r\n", "↵").Replace('\n', '↵').Replace('\r', '↵').Replace('\t', '⇥');
    public string BeforeBoundary => RecoveryExcerpt(Math.Max(0, RecoveryOffset - 10), RecoveryOffset);
    public string AfterBoundary => RecoveryExcerpt(RecoveryOffset, RecoveryOffset + 12);
    public void PreviousParagraph()
    {
        if (_original == null) return;
        var i = RecoveryOffset;
        while (i > 0 && _original[Index(i - 1)] is not ('\r' or '\n')) i--;
        RecoveryOffset = i;
    }
    private void SetRecovery(string original, int completed)
    {
        _original = original;
        _offsets = StringInfo.ParseCombiningCharacters(original);
        _checkpoint = completed;
        RecoveryOffset = completed;
        OnPropertyChanged(nameof(RecoveryLimit));
        OnPropertyChanged(nameof(HasRecovery));
        OnPropertyChanged(nameof(CanOpenCountdown));
    }
    public void RecoverRemaining()
    {
        if (!IsEditable || !HasRecovery) return;
        var remainder = RemainingDraft;
        ClearRecovery();
        _controller.Reset();
        ReplaceDraft(remainder, "Undo recovery");
    }

    public void ClearRecovery()
    {
        _savedOriginal = false;
        _original = null;
        _offsets = [];
        _sessionFingerprint = null;
        _checkpoint = _recoveryOffset = 0;
        _settingsService.SaveProgress(null, immediately: true);
        OnPropertyChanged(nameof(HasRecovery));
        OnPropertyChanged(nameof(CanOpenCountdown));
    }

    private void TrackRecovery(SessionSnapshot snapshot)
    {
        if (snapshot.State == TypingSessionState.Faulted && snapshot.StatusMessage == TypingSessionController.GuardFailure &&
            snapshot.CompletedTextElements == 0) return;
        if (snapshot.State is TypingSessionState.Stopped or TypingSessionState.Faulted &&
            snapshot.TotalTextElements > snapshot.CompletedTextElements && !HasRecovery)
        {
            SetRecovery(_sessionText, snapshot.CompletedTextElements);
            if (PersistDraft)
            {
                _settingsService.SaveDraft(SourceText);
                _savedOriginal = _sessionText != SourceText;
                _settingsService.SaveProgress(new RecoveryPoint(RecoveryPoint.Identify(_sessionText), _checkpoint,
                    _savedOriginal ? _sessionText : null), true);
            }
            return;
        }
        if (!PersistDraft || _sessionText != SourceText) return;
        if (snapshot.State == TypingSessionState.Completed)
        {
            if (_sessionFingerprint is not null || HasRecovery) ClearRecovery();
            return;
        }
        if (snapshot.State is not (TypingSessionState.Typing or TypingSessionState.Paused or TypingSessionState.Faulted)) return;
        var flush = snapshot.State != TypingSessionState.Typing;
        if (snapshot.CompletedTextElements == 0 || snapshot.CompletedTextElements >= snapshot.TotalTextElements ||
            (!flush && _checkpoint > 0 && snapshot.CompletedTextElements < _checkpoint + 12)) return;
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
