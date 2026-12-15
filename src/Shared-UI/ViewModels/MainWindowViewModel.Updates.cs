using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private HttpClient? _updateClient;
    private CancellationTokenSource? _updateRequest;
    private bool _automaticChecks, _checkAgain;
    private PublishedBuild? _available;
    private string _updateStatus = "No check yet.";

    public string CurrentVersion => $"SilentTyper {GitHubUpdates.Installed}";
    public bool AutomaticChecks
    {
        get => _automaticChecks;
        set
        {
            if (!SetProperty(ref _automaticChecks, value)) return;
            if (!value)
            {
                _checkAgain = false;
                _updateRequest?.Cancel();
                SetOffer(null);
                UpdateStatus = "Automatic checks are off.";
            }
            QueueSettingsSave();
            if (value) _ = CheckUpdatesAsync();
        }
    }
    public string UpdateStatus { get => _updateStatus; private set => SetProperty(ref _updateStatus, value); }
    public bool CanCheckUpdates => !Installing && _updateRequest == null;
    public bool HasUpdate => _available != null;
    public string UpdateLabel => $"Update SilentTyper {_available?.Version}?";
    public string DownloadLabel => $"Update";
    private Version? _answered;
    public bool ShowUpdateOffer => _available != null && _answered != _available.Version && IsEditable;

    private void SetOffer(PublishedBuild? build)
    {
        _available = build;
        OnPropertyChanged(nameof(UpdateLabel));
        OnPropertyChanged(nameof(DownloadLabel));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(ShowUpdateOffer));
    }

    private CancellationTokenSource? _installation;
    public bool Installing => _installation != null;
    internal Uri? DownloadUri => _available?.Download;
    public bool ShowInstallStatus { get; private set; }

    // Consume this offer before any asynchronous work. A click cannot be replayed.
    internal PublishedBuild? AnswerUpdate(bool accept)
    {
        if (_disposed || Installing || !IsEditable || _available is not { } build) return null;
        _answered = build.Version;
        SetOffer(null);
        UpdateStatus = "Update skipped. Choose Check now to ask again.";
        return accept ? build : null;
    }

    internal async Task<bool> ApplyUpdateAsync(bool accepted,
        Func<PublishedBuild, CancellationToken, Task> install)
    {
        var build = AnswerUpdate(accepted);
        if (build == null) return false;
        var timeout = _installation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        _checkAgain = false;
        _updateRequest?.Cancel();
        StopPreview();
        IsEditable = false;
        ShowInstallStatus = true;
        OnPropertyChanged(nameof(ShowInstallStatus));
        OnPropertyChanged(nameof(CanCheckUpdates));
        UpdateStatus = $"Verifying and installing {build.Version}…";
        try
        {
            await install(build, timeout.Token);
            return !_disposed;
        }
        catch (Exception error)
        {
            if (!_disposed)
            {
                timeout.Dispose();
                _installation = null;
                IsEditable = true;
                UpdateStatus = error switch
                {
                    DirectoryNotFoundException when IsMac => "Open /Applications/SilentTyper.app and try again.",
                    NotSupportedException when IsMac => "Development copies require a manual update. Keep your installed release separate.",
                    UnauthorizedAccessException when IsMac => "Applications is read-only. Ask an administrator to install the verified update.",
                    UnauthorizedAccessException => "Move SilentTyper to a writable folder and check again.",
                    InvalidDataException => "Update verification failed. Your installation is unchanged.",
                    _ => "Update stopped. Check the connection and app folder, then try Settings → About."
                };
                OnPropertyChanged(nameof(CanCheckUpdates));
            }
            return false;
        }
    }

    internal void StartUpdateChecks(HttpClient client)
    {
        _updateClient = client;
        if (AutomaticChecks) _ = CheckUpdatesAsync();
    }

    private void CheckAfterSession(SessionSnapshot snapshot)
    {
        if (Installing || _updateClient == null || !AutomaticChecks || snapshot.TotalTextElements == 0 ||
            snapshot.State is not (TypingSessionState.Completed or TypingSessionState.Stopped or TypingSessionState.Faulted)) return;
        if (!CanCheckUpdates) _checkAgain = true;
        else _ = CheckUpdatesAsync();
    }

    internal async Task CheckUpdatesAsync()
    {
        if (_disposed || !CanCheckUpdates || _updateClient == null) return;
        using var request = _updateRequest = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCheckUpdates));
        ShowInstallStatus = false;
        OnPropertyChanged(nameof(ShowInstallStatus));
        UpdateStatus = "Checking GitHub…";
        try
        {
            var result = await GitHubUpdates.FetchAsync(_updateClient, request.Token);
            if (_disposed || request.IsCancellationRequested) return;
            SetOffer(result.Version > GitHubUpdates.Installed ? result : null);
            UpdateStatus = HasUpdate ? UpdateLabel
                : result.Version == GitHubUpdates.Installed ? "You’re up to date."
                : $"Installed version is newer than GitHub’s {result.Version}.";

        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or
            InvalidDataException or IOException or System.Text.RegularExpressions.RegexMatchTimeoutException or InvalidOperationException)
        {
            if (Installing) return;
            if (!_disposed) SetOffer(null);
            if (!_disposed) UpdateStatus = request.IsCancellationRequested ? "Check cancelled." :
                "Couldn’t verify the latest GitHub download. Try again later.";
        }
        finally
        {
            _updateRequest = null;
            if (!_disposed && !Installing)
            {
                OnPropertyChanged(nameof(CanCheckUpdates));
                if (_checkAgain && AutomaticChecks)
                {
                    _checkAgain = false;
                    _ = CheckUpdatesAsync();
                }
            }
        }
    }
}
