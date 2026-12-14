using System.Diagnostics;

namespace SilentTyper.Core;

public sealed class TypingSessionController : IDisposable
{
    private static readonly TimeSpan FocusPollInterval = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan MaximumDelaySlice = TimeSpan.FromMilliseconds(20);

    private readonly object _sync = new();
    private readonly TextScheduleBuilder _scheduleBuilder;
    private readonly IInputInjector _injector;
    private readonly IForegroundTargetService _targets;
    private readonly IPhysicalInputGuard _inputGuard;
    private readonly ISystemSessionMonitor _systemMonitor;
    private readonly IStatusCueService _cues;
    private readonly Stopwatch _stopwatch = new();

    private PreparedTypingRun? _run;
    private TargetDescriptor? _target;
    private CancellationTokenSource? _cancellation;
    private Task? _runner;
    private TaskCompletionSource<bool>? _resumeSignal;
    private Timer? _focusTimer;
    private TimeSpan _scheduleOrigin;
    private TimeSpan _accumulatedPause;
    private TimeSpan _pauseStarted;
    private int _nextScheduleIndex;
    private int _completedTextElements;
    private TypingSessionState _state = TypingSessionState.Idle;
    private PauseReason _pauseReason;
    private string _statusMessage = "Ready";
    private bool _disposed;
    private bool _guardActive;
    public bool RequireGuard { get; set; } = true;
    public const string GuardFailure = "Keyboard and mouse protection unavailable. Check permissions before retrying.";
    private const string GuardWarning = "Keyboard and mouse protection unavailable. Use the Stop shortcut.";
    private long _runRevision;

    public TypingSessionController(
        TextScheduleBuilder scheduleBuilder,
        IInputInjector injector,
        IForegroundTargetService targets,
        IPhysicalInputGuard inputGuard,
        ISystemSessionMonitor systemMonitor,
        IStatusCueService cues)
    {
        _scheduleBuilder = scheduleBuilder;
        _injector = injector;
        _targets = targets;
        _inputGuard = inputGuard;
        _systemMonitor = systemMonitor;
        _cues = cues;
        _inputGuard.UnexpectedInput += OnUnexpectedInput;
        _systemMonitor.Suspending += OnSuspending;
    }

    public event EventHandler<SessionSnapshot>? SnapshotChanged;

    public SessionSnapshot Snapshot
    {
        get
        {
            lock (_sync)
            {
                return CreateSnapshot();
            }
        }
    }

    // Progress refreshes should never block the UI behind a native key hold.
    public SessionSnapshot? TryReadSnapshot()
    {
        if (!Monitor.TryEnter(_sync)) return null;
        try { return CreateSnapshot(); }
        finally { Monitor.Exit(_sync); }
    }

    public PreparedTypingRun? PreparedRun
    {
        get
        {
            lock (_sync)
            {
                return _run;
            }
        }
    }

    public SessionCommandResult StartOrResume(string text, TypingOptions options) =>
        StartCoreAsync(text, options, false).GetAwaiter().GetResult();

    public Task<SessionCommandResult> StartOrResumeAsync(string text, TypingOptions options, int? seed = null,
        bool countdownElapsed = false) =>
        StartCoreAsync(text, options, text.Length >= 1000, seed, countdownElapsed);

    private async Task<SessionCommandResult> StartCoreAsync(string text, TypingOptions options, bool background, int? seed = null,
        bool countdownElapsed = false)
    {
        ThrowIfDisposed();
        long preparationRevision;

        lock (_sync)
        {
            if (_state == TypingSessionState.Typing)
            {
                return SessionCommandResult.Failed("Typing is already in progress.");
            }

            if (_state == TypingSessionState.Paused)
            {
                try
                {
                    return ResumeLocked();
                }
                catch (Exception exception)
                {
                    FaultLocked($"Could not resume typing: {exception.Message}", PauseReason.InjectionFailed);
                    _cues.Error();
                    PublishSnapshot();
                    return SessionCommandResult.Failed(_statusMessage);
                }
            }

            if (_state == TypingSessionState.Preparing)
            {
                return SessionCommandResult.Failed("A session is already being prepared.");
            }

            DisposeRunLocked();
            preparationRevision = ++_runRevision;
            _run = null;
            _target = null;
            _nextScheduleIndex = 0;
            _completedTextElements = 0;
            _accumulatedPause = TimeSpan.Zero;
            _pauseReason = PauseReason.None;
            _stopwatch.Reset();
            _state = TypingSessionState.Preparing;
            _statusMessage = "Preparing text…";
        }

        PublishSnapshot();

        PreparedTypingRun run;
        TargetDescriptor target;
        try
        {
            // Pin the destination before building a large schedule. Do not silently switch
            // to whichever window happens to be active when preparation finishes.
            target = _targets.CaptureCurrentTarget();
            run = background
                ? await Task.Run(() => _scheduleBuilder.Prepare(text, options, seed))
                : _scheduleBuilder.Prepare(text, options, seed);
            lock (_sync)
            {
                if (_disposed || _runRevision != preparationRevision || _state != TypingSessionState.Preparing)
                    return SessionCommandResult.Failed("Session preparation was cancelled.");
            }
            var preparation = _injector.PrepareForSession();
            if (!preparation.Success)
            {
                throw new InvalidOperationException(preparation.Message ?? "The keyboard state could not be prepared.");
            }

            if (!_targets.IsCurrent(target))
            {
                throw new InvalidOperationException("Focus changed before typing could start.");
            }
        }
        catch (Exception exception)
        {
            lock (_sync)
            {
                if (_state != TypingSessionState.Preparing || preparationRevision != _runRevision || _disposed)
                {
                    return SessionCommandResult.Failed("Session preparation was cancelled.");
                }

                _state = TypingSessionState.Faulted;
                _statusMessage = exception.Message;
            }

            _cues.Error();
            PublishSnapshot();
            return SessionCommandResult.Failed(exception.Message);
        }

        lock (_sync)
        {
            if (_state != TypingSessionState.Preparing || preparationRevision != _runRevision || _disposed)
            {
                return SessionCommandResult.Failed("Session preparation was cancelled.");
            }

            // The countdown supplies the initial wait. Translate every deadline by
            // the same amount so corrections, pauses and key spacing stay intact.
            _scheduleOrigin = countdownElapsed ? run.Schedule[0].DueAt : TimeSpan.Zero;
            _run = run;
            _target = target;
            _nextScheduleIndex = 0;
            _completedTextElements = 0;
            _accumulatedPause = TimeSpan.Zero;
            _pauseReason = PauseReason.None;
            _cancellation = new CancellationTokenSource();
            _resumeSignal = null;

            _guardActive = TryStartGuard();
            if (!_guardActive && RequireGuard)
            {
                FaultLocked(GuardFailure, PauseReason.InjectionFailed);
                PublishSnapshot();
                return SessionCommandResult.Failed(GuardFailure);
            }
            _stopwatch.Restart();

            _state = TypingSessionState.Typing;
            _statusMessage = _guardActive
                ? $"Typing into {target.DisplayName}"
                : $"Typing into {target.DisplayName}. {GuardWarning}";
            StartFocusTimerLocked();
            var token = _cancellation.Token;
            _runner = Task.Run(() => RunScheduleAsync(token));
        }

        _cues.Started();
        PublishSnapshot();
        return SessionCommandResult.Ok($"Typing into {target.DisplayName}.");
    }

    public SessionCommandResult Pause(PauseReason reason = PauseReason.UserRequested)
    {
        ThrowIfDisposed();
        lock (_sync)
        {
            if (_state != TypingSessionState.Typing)
            {
                return SessionCommandResult.Failed("There is no active typing session to pause.");
            }

            PauseLocked(reason, MessageForPause(reason));
        }

        _cues.Paused();
        PublishSnapshot();
        return SessionCommandResult.Ok("Typing paused.");
    }

    public SessionCommandResult Stop()
    {
        ThrowIfDisposed();
        lock (_sync)
        {
            if (_state is TypingSessionState.Idle or TypingSessionState.Stopped)
            {
                return SessionCommandResult.Failed("There is no session to stop.");
            }

            _runRevision++;
            _cancellation?.Cancel();
            _resumeSignal?.TrySetCanceled();
            _resumeSignal = null;
            StopSafetyServicesLocked();
            if (_state == TypingSessionState.Paused) _accumulatedPause += _stopwatch.Elapsed - _pauseStarted;
            _stopwatch.Stop();
            _state = TypingSessionState.Stopped;
            _pauseReason = PauseReason.None;
            _statusMessage = "Stopped. Text already sent was left unchanged.";
        }

        _cues.Stopped();
        PublishSnapshot();
        return SessionCommandResult.Ok("Typing stopped.");
    }

    public SessionCommandResult Reset()
    {
        ThrowIfDisposed();
        lock (_sync)
        {
            if (_state is TypingSessionState.Typing or TypingSessionState.Paused or TypingSessionState.Preparing)
            {
                return SessionCommandResult.Failed("Stop the active session before resetting it.");
            }

            DisposeRunLocked();
            _run = null;
            _target = null;
            _nextScheduleIndex = 0;
            _completedTextElements = 0;
            _accumulatedPause = TimeSpan.Zero;
            _pauseStarted = TimeSpan.Zero;
            _stopwatch.Reset();
            _state = TypingSessionState.Idle;
            _pauseReason = PauseReason.None;
            _statusMessage = "Ready";
        }

        PublishSnapshot();
        return SessionCommandResult.Ok("Session reset.");
    }

    public string GetUnsentRemainder()
    {
        lock (_sync)
        {
            return _run?.GetUnsentRemainder(_completedTextElements) ?? string.Empty;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            _disposed = true;
            _runRevision++;
            _cancellation?.Cancel();
            _resumeSignal?.TrySetCanceled();
            _resumeSignal = null;
            StopSafetyServicesLocked();
            DisposeRunLocked();
        }

        _inputGuard.UnexpectedInput -= OnUnexpectedInput;
        _systemMonitor.Suspending -= OnSuspending;
        if (_targets is IDisposable targets) targets.Dispose();
        _inputGuard.Dispose();
        _systemMonitor.Dispose();
        if (_injector is IDisposable disposableInjector) disposableInjector.Dispose();
    }

    private SessionCommandResult ResumeLocked()
    {
        if (_target is null || !_targets.StillExists(_target))
        {
            FaultLocked("The original target window is no longer available.", PauseReason.TargetClosed);
            _cues.Error();
            PublishSnapshot();
            return SessionCommandResult.Failed(_statusMessage);
        }

        if (!_targets.IsCurrent(_target))
        {
            _statusMessage = $"Focus {_target.DisplayName} before resuming.";
            PublishSnapshot();
            return SessionCommandResult.Failed(_statusMessage);
        }

        var preparation = _injector.PrepareForSession();
        if (!preparation.Success)
        {
            _statusMessage = preparation.Message ?? "The keyboard state could not be prepared.";
            _cues.Error();
            PublishSnapshot();
            return SessionCommandResult.Failed(_statusMessage);
        }

        if (!_targets.IsCurrent(_target))
        {
            _statusMessage = $"Focus {_target.DisplayName} before resuming.";
            PublishSnapshot();
            return SessionCommandResult.Failed(_statusMessage);
        }

        _guardActive = TryStartGuard();
        if (!_guardActive && RequireGuard)
        {
            _statusMessage = GuardFailure;
            PublishSnapshot();
            return SessionCommandResult.Failed(GuardFailure);
        }

        _accumulatedPause += _stopwatch.Elapsed - _pauseStarted;
        _pauseReason = PauseReason.None;
        _state = TypingSessionState.Typing;
        _statusMessage = _guardActive ? $"Typing into {_target.DisplayName}" : GuardWarning;
        StartFocusTimerLocked();
        _resumeSignal?.TrySetResult(true);
        _resumeSignal = null;
        _cues.Started();
        PublishSnapshot();
        return SessionCommandResult.Ok("Typing resumed.");
    }

    private async Task RunScheduleAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                ScheduledInput item = null!;
                TimeSpan remaining = TimeSpan.Zero;
                Task? resumeWait = null;

                lock (_sync)
                {
                    if (cancellationToken.IsCancellationRequested || _disposed) return;
                    if (_state is TypingSessionState.Completed or TypingSessionState.Stopped or TypingSessionState.Faulted)
                    {
                        return;
                    }

                    if (_state == TypingSessionState.Paused)
                    {
                        resumeWait = (_resumeSignal ??= NewResumeSignal()).Task;
                    }
                    else if (_run is null || _nextScheduleIndex >= _run.Schedule.Count)
                    {
                        CompleteLocked();
                        _cues.Completed();
                        PublishSnapshot();
                        return;
                    }
                    else
                    {
                        item = _run.Schedule[_nextScheduleIndex];
                        remaining = item.DueAt - _scheduleOrigin - GetActiveElapsedLocked();
                    }
                }

                if (resumeWait is not null)
                {
                    await resumeWait.WaitAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (remaining > TimeSpan.Zero)
                {
                    var slice = remaining < MaximumDelaySlice ? remaining : MaximumDelaySlice;
                    await Task.Delay(slice, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var publish = false;
                var cueError = false;
                var completed = false;
                lock (_sync)
                {
                    if (cancellationToken.IsCancellationRequested || _disposed) return;
                    if (_state != TypingSessionState.Typing || _target is null)
                    {
                        continue;
                    }

                    if (_guardActive && !_inputGuard.IsActive)
                    {
                        PauseLocked(PauseReason.InjectionFailed, GuardFailure);
                        publish = true;
                    }
                    else if (!_targets.StillExists(_target))
                    {
                        PauseLocked(PauseReason.TargetClosed, "The target window closed. The unsent remainder was preserved.");
                        publish = true;
                        cueError = true;
                    }
                    else if (!_targets.IsCurrent(_target))
                    {
                        PauseLocked(PauseReason.FocusChanged, "Focus changed. Return to the original target and press Resume.");
                        publish = true;
                    }
                    else
                    {
                        var result = _injector.Inject(item.Action);
                        if (!result.Success)
                        {
                            PauseLocked(
                                PauseReason.InjectionFailed,
                                result.Message ?? $"The system rejected an input event (error {result.NativeErrorCode}).");
                            publish = true;
                            cueError = true;
                        }
                        else
                        {
                            _nextScheduleIndex++;
                            _completedTextElements = Math.Max(_completedTextElements, item.CompletedTextElements);
                            publish = true;
                            if (_nextScheduleIndex >= _run!.Schedule.Count)
                            {
                                CompleteLocked();
                                completed = true;
                            }
                        }
                    }
                }

                if (cueError)
                {
                    _cues.Error();
                }
                else if (completed)
                {
                    _cues.Completed();
                }

                if (publish)
                {
                    PublishSnapshot();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            var publish = false;
            lock (_sync)
            {
                if (!cancellationToken.IsCancellationRequested && !_disposed && _state is TypingSessionState.Typing or TypingSessionState.Paused)
                {
                    FaultLocked($"Typing stopped after an unexpected input error: {exception.Message}", PauseReason.InjectionFailed);
                    publish = true;
                }
            }

            if (publish)
            {
                _cues.Error();
                PublishSnapshot();
            }
        }
    }

    private bool TryStartGuard()
    {
        try
        {
            return _inputGuard.Start() && _inputGuard.IsActive;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void CheckFocus(object? revision)
    {
        try
        {
            var shouldPause = false;
            lock (_sync)
            {
                if (revision is not long current || _runRevision != current || _disposed) return;
                if (_state == TypingSessionState.Typing && _target is not null && !_targets.IsCurrent(_target))
                {
                    PauseLocked(PauseReason.FocusChanged, MessageForPause(PauseReason.FocusChanged));
                    shouldPause = true;
                }
            }
            if (shouldPause) { _cues.Paused(); PublishSnapshot(); }
        }
        catch (Exception exception)
        {
            var publish = false;
            lock (_sync)
            {
                if (!_disposed && revision is long current && current == _runRevision && _state == TypingSessionState.Typing)
                {
                    _state = TypingSessionState.Faulted;
                    _pauseReason = PauseReason.FocusChanged;
                    _statusMessage = $"Target focus could not be verified: {exception.Message}";
                    _stopwatch.Stop();
                    StopSafetyServicesLocked();
                    publish = true;
                }
            }

            if (publish)
            {
                _cues.Error();
                PublishSnapshot();
            }
        }
    }

    private void PauseLocked(PauseReason reason, string message)
    {
        _pauseStarted = _stopwatch.Elapsed;
        _pauseReason = reason;
        _state = TypingSessionState.Paused;
        _statusMessage = message;
        _resumeSignal = NewResumeSignal();
        StopSafetyServicesLocked();
    }

    private void CompleteLocked()
    {
        StopSafetyServicesLocked();
        _stopwatch.Stop();
        _state = TypingSessionState.Completed;
        _pauseReason = PauseReason.None;
        _statusMessage = "Typing finished";
    }

    private void StartFocusTimerLocked()
    {
        _focusTimer?.Dispose();
        _focusTimer = new Timer(CheckFocus, _runRevision, FocusPollInterval, FocusPollInterval);
    }

    private void StopSafetyServicesLocked()
    {
        _focusTimer?.Dispose();
        _focusTimer = null;
        _inputGuard.Stop();
    }

    private void DisposeRunLocked()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        _resumeSignal = null;
        _runner = null;
    }

    private void FaultLocked(string message, PauseReason reason)
    {
        if (_state == TypingSessionState.Paused) _accumulatedPause += _stopwatch.Elapsed - _pauseStarted;
        _stopwatch.Stop();
        _state = TypingSessionState.Faulted;
        _pauseReason = reason;
        _statusMessage = message;
        _cancellation?.Cancel();
        _resumeSignal?.TrySetCanceled();
        _resumeSignal = null;
        StopSafetyServicesLocked();
    }

    private TimeSpan GetActiveElapsedLocked()
    {
        var paused = _state == TypingSessionState.Paused
            ? _accumulatedPause + (_stopwatch.Elapsed - _pauseStarted)
            : _accumulatedPause;
        return _stopwatch.Elapsed - paused;
    }

    private SessionSnapshot CreateSnapshot()
    {
        var activeElapsed = GetActiveElapsedLocked();
        var duration = _run is null ? TimeSpan.Zero : _run.TargetDuration - _scheduleOrigin;
        return new SessionSnapshot(
            _state,
            _pauseReason,
            _completedTextElements,
            _run?.TextElements.Count ?? 0,
            activeElapsed,
            duration > activeElapsed ? duration - activeElapsed : TimeSpan.Zero,
            _target?.DisplayName ?? "None",
            _statusMessage);
    }

    private void PublishSnapshot()
    {
        SessionSnapshot snapshot;
        lock (_sync)
        {
            snapshot = CreateSnapshot();
        }

        SnapshotChanged?.Invoke(this, snapshot);
    }

    private void OnUnexpectedInput(object? sender, EventArgs eventArgs) =>
        QueueInterruption();

    private void QueueInterruption()
    {
        var revision = Interlocked.Read(ref _runRevision);
        Task.Run(() =>
        {
            lock (_sync)
            {
                if (!_disposed && revision == _runRevision) TryPauseFromSystem(PauseReason.UnexpectedPhysicalInput);
            }
        });
    }

    private void OnSuspending(object? sender, EventArgs eventArgs) =>
        Suspend();

    private void Suspend()
    {
        lock (_sync)
        {
            if (_disposed) return;
            if (_state == TypingSessionState.Preparing)
                FaultLocked("Preparation cancelled for sleep.", PauseReason.SystemSuspending);
            else if (_state == TypingSessionState.Typing)
                PauseLocked(PauseReason.SystemSuspending, MessageForPause(PauseReason.SystemSuspending));
            else return;
        }
        PublishSnapshot();
    }

    private void TryPauseFromSystem(PauseReason reason)
    {
        try
        {
            Pause(reason);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private static TaskCompletionSource<bool> NewResumeSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static string MessageForPause(PauseReason reason) => reason switch
    {
        PauseReason.FocusChanged => "Focus changed. Return to the original target and press Resume.",
        PauseReason.UnexpectedPhysicalInput => "A physical input was blocked. Press Resume when ready.",
        PauseReason.SystemSuspending => "The system is suspending. Resume only after returning to the target.",
        _ => "Paused"
    };

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
