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
            }
            QueueSettingsSave();
            if (value) _ = CheckUpdatesAsync();
        }
    }
    public string UpdateStatus { get => _updateStatus; private set => SetProperty(ref _updateStatus, value); }
    public bool CanCheckUpdates => _updateRequest == null;
    public bool HasUpdate => _available != null;
    public string UpdateLabel => $"Download {_available?.Version}";
    internal Uri? DownloadUri => _available?.Download;

    internal void UpdateOpenFailed() => UpdateStatus = "Couldn’t open the browser. Visit github.com/Silent-Typer/SilentTyper.";

    internal void StartUpdateChecks(HttpClient client)
    {
        _updateClient = client;
        if (AutomaticChecks) _ = CheckUpdatesAsync();
    }

    private void CheckAfterSession(SessionSnapshot snapshot)
    {
        if (_updateClient == null || !AutomaticChecks || snapshot.TotalTextElements == 0 ||
            snapshot.State is not (TypingSessionState.Completed or TypingSessionState.Stopped or TypingSessionState.Faulted)) return;
        if (!CanCheckUpdates) _checkAgain = true;
        else _ = CheckUpdatesAsync();
    }

    internal async Task CheckUpdatesAsync()
    {
        if (_disposed || !CanCheckUpdates || _updateClient == null) return;
        using var request = _updateRequest = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCheckUpdates));
        UpdateStatus = "Checking GitHub…";
        try
        {
            var result = await GitHubUpdates.FetchAsync(_updateClient, request.Token);
            if (_disposed || request.IsCancellationRequested) return;
            _available = result.Version > GitHubUpdates.Installed ? result : null;
            UpdateStatus = HasUpdate ? $"Version {result.Version} is available."
                : result.Version == GitHubUpdates.Installed ? "You’re up to date."
                : $"Installed version is newer than GitHub’s {result.Version}.";
            OnPropertyChanged(nameof(UpdateLabel));
            OnPropertyChanged(nameof(HasUpdate));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or
            InvalidDataException or IOException or System.Text.RegularExpressions.RegexMatchTimeoutException or InvalidOperationException)
        {
            if (!_disposed) UpdateStatus = request.IsCancellationRequested ? "Check cancelled." :
                "Couldn’t verify the latest GitHub download. Try again later.";
        }
        finally
        {
            _updateRequest = null;
            if (!_disposed)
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
