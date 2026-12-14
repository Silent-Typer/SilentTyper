using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.Core;

namespace SilentTyper.Core.Tests;

[TestClass]
public sealed class TypingSessionControllerTests
{
    [TestMethod]
    public async Task LargeDraftCanBeStoppedBeforeDispatch()
    {
        using var fixture = new SessionFixture();
        var pending = fixture.Controller.StartOrResumeAsync(new string('a', 100_000),
            new TypingOptions(10, TimingMode.HumanLike, 0));
        fixture.Controller.Stop();
        await pending;
        Assert.AreEqual(TypingSessionState.Stopped, fixture.Controller.Snapshot.State);
        Assert.AreEqual(0, fixture.Injector.Actions.Count);
    }

    [TestMethod]
    public async Task CancelledPreparationCannotReplaceAStartedNewSession()
    {
        using var fixture = new SessionFixture();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var captureCount = 0;
        fixture.Targets.OnCapture = () =>
        {
            if (Interlocked.Increment(ref captureCount) == 1)
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(3))) throw new TimeoutException();
                return new("old", 1, "Old", "Old target");
            }
            return new("new", 2, "New", "New target");
        };
        var firstStart = Task.Run(() => fixture.Controller.StartOrResume("OLD", new TypingOptions(250, TimingMode.Constant, 0)));
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(3)));
            fixture.Controller.Stop();
            Assert.IsTrue(fixture.Controller.StartOrResume("NEW", new TypingOptions(250, TimingMode.Constant, 0)).Success);
        }
        finally
        {
            release.Set();
        }
        Assert.IsFalse((await firstStart).Success);
        await WaitForState(fixture.Controller, TypingSessionState.Completed);
        Assert.AreEqual("NEW", string.Concat(fixture.Injector.Actions.Select(action => action.Text)));
        Assert.AreEqual("New target", fixture.Controller.Snapshot.TargetName);
    }

    [TestMethod]
    public async Task FastConstantSessionProducesExactUnicodeSequence()
    {
        using var fixture = new SessionFixture();
        const string expected = "Exact global hotkey typing: Caf\u00e9 \U0001F642.\nSecond line.";
        var result = await fixture.Controller.StartOrResumeAsync(expected, new TypingOptions(250, TimingMode.Constant, 2));
        Assert.IsTrue(result.Success);
        await WaitForState(fixture.Controller, TypingSessionState.Completed);
        var actual = string.Concat(fixture.Injector.Actions.Select(action =>
            action.Kind == InputActionKind.Enter ? "\n" : action.Text));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public async Task ResetClearsPreviousRunTimingAndProgress()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume("abc", new TypingOptions(250, TimingMode.Constant, 0));
        await WaitForState(fixture.Controller, TypingSessionState.Completed);

        Assert.IsTrue(fixture.Controller.Reset().Success);
        Assert.AreEqual(TimeSpan.Zero, fixture.Controller.Snapshot.ActiveElapsed);
        Assert.AreEqual(TimeSpan.Zero, fixture.Controller.Snapshot.Remaining);
        Assert.AreEqual(0, fixture.Controller.Snapshot.TotalTextElements);
        Assert.AreEqual(string.Empty, fixture.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public async Task StopDoesNotCountTimeSpentPausedAsTyping()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume("abcdefghijklmnop", new TypingOptions(250, TimingMode.Constant, 0));
        fixture.Controller.Pause();
        var activeBefore = fixture.Controller.Snapshot.ActiveElapsed;
        await Task.Delay(150);

        fixture.Controller.Stop();

        Assert.IsTrue((fixture.Controller.Snapshot.ActiveElapsed - activeBefore).TotalMilliseconds < 50);
        Assert.AreEqual("abcdefghijklmnop", fixture.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public void ResumePlatformExceptionFaultsWithoutEscapingOrSendingText()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume("abcdefghijklmnop", new TypingOptions(250, TimingMode.Constant, 0));
        fixture.Controller.Pause();
        fixture.Targets.ThrowOnFocusCheck = true;

        var result = fixture.Controller.StartOrResume(string.Empty, new TypingOptions(100, TimingMode.Constant, 0));

        Assert.IsFalse(result.Success);
        Assert.AreEqual(TypingSessionState.Faulted, fixture.Controller.Snapshot.State);
        Assert.IsFalse(fixture.Guard.IsActive);
        Assert.AreEqual("abcdefghijklmnop", fixture.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public async Task SessionTypesExactActionsAndCompletes()
    {
        using var fixture = new SessionFixture();
        var result = fixture.Controller.StartOrResume("abc", new TypingOptions(250, TimingMode.Constant, 0));

        Assert.IsTrue(result.Success);
        await WaitForState(fixture.Controller, TypingSessionState.Completed);
        Assert.AreEqual("abc", string.Concat(fixture.Injector.Actions.Select(action => action.Text)));
        Assert.AreEqual(3, fixture.Controller.Snapshot.CompletedTextElements);
    }

    [TestMethod]
    public async Task FocusLossPausesWithoutSendingNextAction()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume(new string('x', 20), new TypingOptions(250, TimingMode.Constant, 0));
        await Task.Delay(60);
        fixture.Targets.IsForeground = false;

        await WaitForState(fixture.Controller, TypingSessionState.Paused);
        var count = fixture.Injector.Actions.Count;
        await Task.Delay(100);
        Assert.AreEqual(count, fixture.Injector.Actions.Count);
        Assert.AreEqual(PauseReason.FocusChanged, fixture.Controller.Snapshot.PauseReason);
    }

    [TestMethod]
    public async Task UnexpectedInputPausesAndCanResumeSameTarget()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume(new string('x', 10), new TypingOptions(250, TimingMode.Constant, 0));
        fixture.Guard.Trigger();
        await WaitForState(fixture.Controller, TypingSessionState.Paused);

        var result = fixture.Controller.StartOrResume(string.Empty, new TypingOptions(100, TimingMode.Constant, 0));
        Assert.IsTrue(result.Success);
        await WaitForState(fixture.Controller, TypingSessionState.Completed);
        Assert.AreEqual(10, fixture.Controller.Snapshot.CompletedTextElements);
    }

    [TestMethod]
    public async Task InjectionFailurePreservesRemainder()
    {
        using var fixture = new SessionFixture();
        fixture.Injector.FailAfter = 1;
        fixture.Controller.StartOrResume("abcd", new TypingOptions(250, TimingMode.Constant, 0));

        await WaitForState(fixture.Controller, TypingSessionState.Paused);
        Assert.AreEqual(PauseReason.InjectionFailed, fixture.Controller.Snapshot.PauseReason);
        Assert.AreEqual("bcd", fixture.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public void UnsupportedControlFaultsCleanlyInsteadOfEscapingTheController()
    {
        using var fixture = new SessionFixture();

        var result = fixture.Controller.StartOrResume("valid\0invalid", new TypingOptions(100, TimingMode.HumanLike, 0));

        Assert.IsFalse(result.Success);
        Assert.AreEqual(TypingSessionState.Faulted, fixture.Controller.Snapshot.State);
        StringAssert.Contains(fixture.Controller.Snapshot.StatusMessage, "Unsupported control character");
    }

    [TestMethod]
    public async Task UnexpectedInjectorExceptionFaultsAndStopsSafetyServices()
    {
        using var fixture = new SessionFixture();
        fixture.Injector.ThrowAfter = 1;

        fixture.Controller.StartOrResume("abcd", new TypingOptions(250, TimingMode.Constant, 0));

        await WaitForState(fixture.Controller, TypingSessionState.Faulted);
        Assert.IsFalse(fixture.Guard.IsActive);
        StringAssert.Contains(fixture.Controller.Snapshot.StatusMessage, "unexpected input error");
    }

    [TestMethod]
    public async Task ClosedTargetCannotBeResumedAndPreservesRemainder()
    {
        using var fixture = new SessionFixture();
        fixture.Controller.StartOrResume(new string('x', 12), new TypingOptions(250, TimingMode.Constant, 0));
        fixture.Guard.Trigger();
        await WaitForState(fixture.Controller, TypingSessionState.Paused);
        fixture.Targets.Exists = false;

        var result = fixture.Controller.StartOrResume(string.Empty, new TypingOptions(100, TimingMode.Constant, 0));

        Assert.IsFalse(result.Success);
        Assert.AreEqual(TypingSessionState.Faulted, fixture.Controller.Snapshot.State);
        Assert.IsTrue(fixture.Controller.GetUnsentRemainder().Length > 0);
    }

    [TestMethod]
    public void ControllerDisposesOwnedInjectorResource()
    {
        var fixture = new SessionFixture();

        fixture.Controller.Dispose();

        Assert.IsTrue(fixture.Injector.IsDisposed);
    }

    [TestMethod]
    public async Task ElapsedCountdownReplacesOnlyFirstWait()
    {
        using var fixture = new SessionFixture();
        var options = new TypingOptions(60, TimingMode.Constant, 0, ExactIntervalMs: 60000);
        Assert.IsTrue((await fixture.Controller.StartOrResumeAsync("AB", options, countdownElapsed: true)).Success);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (fixture.Controller.Snapshot.CompletedTextElements == 0) await Task.Delay(5, timeout.Token);
        var snapshot = fixture.Controller.Snapshot;
        Assert.AreEqual(1, snapshot.CompletedTextElements);
        Assert.IsTrue(snapshot.Remaining.TotalSeconds is > 58 and <= 60);
        fixture.Controller.Stop();
        Assert.AreEqual("B", fixture.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public async Task CapitalizedSentencesFinishWithIntentionalPauseAndResume()
    {
        using var fixture = new SessionFixture();
        const string text = "First sentence. Second one! Third?";
        var options = new TypingOptions(60, TimingMode.Constant, 0, ExactIntervalMs: 25);
        Assert.IsTrue((await fixture.Controller.StartOrResumeAsync(text, options, countdownElapsed: true)).Success);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (fixture.Controller.Snapshot.CompletedTextElements < 3) await Task.Delay(5, timeout.Token);
        Assert.IsTrue(fixture.Controller.Pause().Success);
        var paused = fixture.Controller.Snapshot;
        await Task.Delay(80);
        Assert.AreEqual(PauseReason.UserRequested, paused.PauseReason);
        Assert.AreEqual(paused.CompletedTextElements, fixture.Controller.Snapshot.CompletedTextElements);
        Assert.IsTrue((await fixture.Controller.StartOrResumeAsync(text, options)).Success);
        await WaitForState(fixture.Controller, TypingSessionState.Completed);
        Assert.AreEqual(text, string.Concat(fixture.Injector.Actions.Select(action => action.Text)));
    }

    [TestMethod]
    public void GuardFailureBlocksStrictStartAndResume()
    {
        using var f = new SessionFixture();
        var options = new TypingOptions(10, TimingMode.Constant, 0);
        f.Guard.Available = false;
        Assert.IsFalse(f.Controller.StartOrResume("text", options).Success);
        Assert.AreEqual(0, f.Injector.Actions.Count);
        f.Guard.Available = true;
        Assert.IsTrue(f.Controller.StartOrResume("text", options).Success);
        f.Controller.Pause();
        f.Guard.Available = false;
        Assert.IsFalse(f.Controller.StartOrResume("text", options).Success);
        Assert.AreEqual(TypingSessionState.Paused, f.Controller.Snapshot.State);
        f.Controller.RequireGuard = false;
        Assert.IsTrue(f.Controller.StartOrResume("text", options).Success);
        Assert.IsTrue(f.Controller.Snapshot.StatusMessage.Contains("unavailable"));
    }

    [TestMethod]
    public async Task LossOfActiveGuardPausesBeforeNextAction()
    {
        using var f = new SessionFixture();
        f.Controller.StartOrResume("text", new TypingOptions(60, TimingMode.Constant, 0));
        f.Guard.Stop();
        await WaitForState(f.Controller, TypingSessionState.Paused);
        Assert.AreEqual(0, f.Injector.Actions.Count);
        Assert.AreEqual("text", f.Controller.GetUnsentRemainder());
    }

    [TestMethod]
    public void SleepFreezesPositionAndRequiresExplicitResumeAcrossRuns()
    {
        using var f = new SessionFixture();
        for (var i = 0; i < 5; i++)
        {
            var options = new TypingOptions(10, TimingMode.Constant, 0);
            Assert.IsTrue(f.Controller.StartOrResume("draft", options).Success);
            f.Monitor.Sleep();
            Assert.AreEqual(PauseReason.SystemSuspending, f.Controller.Snapshot.PauseReason);
            Assert.IsFalse(f.Guard.IsActive);
            Assert.AreEqual("draft", f.Controller.GetUnsentRemainder());
            Assert.IsTrue(f.Controller.StartOrResume("draft", options).Success);
            f.Controller.Stop();
        }
        Assert.AreEqual(0, f.Injector.Actions.Count);
    }

    private static async Task WaitForState(TypingSessionController controller, TypingSessionState state)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (controller.Snapshot.State != state)
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class SessionFixture : IDisposable
    {
        public SessionFixture()
        {
            Controller = new TypingSessionController(new TextScheduleBuilder(), Injector, Targets, Guard, Monitor, Cues);
        }

        public FakeInjector Injector { get; } = new();
        public FakeTargets Targets { get; } = new();
        public FakeGuard Guard { get; } = new();
        public FakeMonitor Monitor { get; } = new();
        public FakeCues Cues { get; } = new();
        public TypingSessionController Controller { get; }

        public void Dispose() => Controller.Dispose();
    }

    private sealed class FakeInjector : IInputInjector, IDisposable
    {
        public List<InputAction> Actions { get; } = [];
        public int FailAfter { get; set; } = int.MaxValue;
        public int ThrowAfter { get; set; } = int.MaxValue;
        public bool IsDisposed { get; private set; }

        public InjectionResult PrepareForSession() => InjectionResult.Ok;

        public InjectionResult Inject(InputAction action)
        {
            if (Actions.Count >= ThrowAfter)
            {
                throw new InvalidOperationException("Simulated injector exception");
            }

            if (Actions.Count >= FailAfter)
            {
                return InjectionResult.Failed(5, "Simulated failure");
            }

            Actions.Add(action);
            return InjectionResult.Ok;
        }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class FakeTargets : IForegroundTargetService
    {
        public bool IsForeground { get; set; } = true;
        public bool Exists { get; set; } = true;
        public bool ThrowOnFocusCheck { get; set; }
        public Func<TargetDescriptor>? OnCapture { get; set; }
        public TargetDescriptor CaptureCurrentTarget() => OnCapture?.Invoke() ?? new("target", 1, "Test", "Test target");
        public bool IsCurrent(TargetDescriptor target) => ThrowOnFocusCheck
            ? throw new InvalidOperationException("Simulated focus failure")
            : IsForeground;
        public bool StillExists(TargetDescriptor target) => Exists;
    }

    private sealed class FakeGuard : IPhysicalInputGuard
    {
        public event EventHandler? UnexpectedInput;
        public bool IsActive { get; private set; }
        public bool Available = true;
        public bool Start() => IsActive = Available;
        public void Stop() => IsActive = false;
        public void Trigger() => UnexpectedInput?.Invoke(this, EventArgs.Empty);
        public void Dispose() { }
    }

    private sealed class FakeMonitor : ISystemSessionMonitor
    {
#pragma warning disable CS0067
        public event EventHandler? Suspending;
        public void Sleep() => Suspending?.Invoke(this, EventArgs.Empty);
#pragma warning restore CS0067
        public void Dispose() { }
    }

    private sealed class FakeCues : IStatusCueService
    {
        public bool Enabled { get; set; } = true;
        public void Started() { }
        public void Paused() { }
        public void Completed() { }
        public void Stopped() { }
        public void Error() { }
    }
}
