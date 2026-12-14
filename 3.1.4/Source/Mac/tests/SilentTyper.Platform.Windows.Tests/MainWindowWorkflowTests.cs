using Avalonia.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.App.Services;
using SilentTyper.App.ViewModels;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows.Tests;

[TestClass]
public sealed class MainWindowWorkflowTests
{
    private sealed class TestPermissions : IPermissionService
    {
        public bool HasRequiredPermissions { get; set; }
        public bool Requested { get; private set; }
        public void RequestPermissions() => Requested = true;
        public void ResetPermissions() => HasRequiredPermissions = false;
    }

    [TestMethod]
    public void CustomDelayPersistsAndMissingAccessBlocksBothStartPaths()
    {
        var directory = Directory.CreateTempSubdirectory("SilentTyper-delay-");
        try
        {
            var settings = new SettingsService(directory.FullName);
            var permissions = new TestPermissions();
            var clock = new ManualClock();
            var targets = new FakeTargets();
            MainWindowViewModel Create() => new(settings, _ => new DesktopServices(new FakeInjector(),
                targets, new FakeGuard(), new FakeMonitor(), new FakeCues(), new FakeHotkeys(), permissions), clock);
            using (var model = Create())
            {
                model.SourceText = "Custom delay";
                model.StartDelaySeconds = 0.25m;
                Assert.IsNull(model.SelectedDelay);
                model.PrimaryCommand.Execute(null);
                Assert.IsFalse(model.IsCountingDown);
                Assert.IsTrue(model.NeedsPermission);
                model.StartOrResume();
                StringAssert.Contains(model.StatusText, "Accessibility");
                model.GrantPermissionCommand.Execute(null);
                Assert.IsTrue(permissions.Requested);
                permissions.HasRequiredPermissions = true;
                model.PrimaryCommand.Execute(null);
                Assert.IsTrue(model.IsCountingDown);
                Assert.IsFalse(model.NeedsPermission);
                Assert.AreEqual(0.25m, model.CountdownSeconds);
                clock.Advance(TimeSpan.FromMilliseconds(249));
                model.CheckCountdown();
                Assert.IsTrue(model.IsCountingDown);
                permissions.HasRequiredPermissions = false;
                clock.Advance(TimeSpan.FromMilliseconds(1));
                model.CheckCountdown();
                Assert.IsFalse(model.IsCountingDown);
                Assert.IsTrue(model.IsEditable);
                Assert.IsTrue(model.NeedsPermission);
                Assert.AreEqual(0, targets.CaptureCount);
            }
            using var restored = Create();
            Assert.AreEqual(0.25m, restored.StartDelaySeconds);
            restored.SelectedDelay = 10;
            Assert.AreEqual(10m, restored.StartDelaySeconds);
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void RefreshDetectsGrantAndCancelsPendingCountdownOnRevocation()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var permissions = new TestPermissions();
            var targets = new FakeTargets();
            using var model = new MainWindowViewModel(new SettingsService(directory.FullName),
                _ => new DesktopServices(new FakeInjector(), targets, new FakeGuard(), new FakeMonitor(),
                    new FakeCues(), new FakeHotkeys(), permissions), new ManualClock());
            model.SourceText = "One. Two.";
            Assert.IsTrue(model.NeedsPermission);
            permissions.HasRequiredPermissions = true;
            Assert.IsTrue(model.RefreshPermissions());
            Assert.IsFalse(model.NeedsPermission);
            model.PrimaryCommand.Execute(null);
            Assert.IsTrue(model.IsCountingDown);
            permissions.HasRequiredPermissions = false;
            Assert.IsFalse(model.RefreshPermissions());
            Assert.IsFalse(model.IsCountingDown);
            Assert.IsTrue(model.NeedsPermission);
            Assert.AreEqual(0, targets.CaptureCount);
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void UnavailableShortcutsKeepCountdownUsableWithoutSuggestingInactiveKeys()
    {
        var directory = Path.GetFullPath(Path.Combine(Path.GetTempPath(), $"SilentTyper-shortcut-qa-{Guid.NewGuid():N}"));
        Assert.AreEqual(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(directory));
        Directory.CreateDirectory(directory);
        try
        {
            var hotkeys = new FakeHotkeys { RejectRegistration = true };
            using var model = new MainWindowViewModel(new SettingsService(directory),
                _ => new DesktopServices(new FakeInjector(), new FakeTargets(), new FakeGuard(), new FakeMonitor(), new FakeCues(), hotkeys));
            model.SelectedPreset = "Constant";
            model.WordsPerMinute = 60;
            model.SourceText = "A. B.";
            Assert.AreEqual("00:01", model.EstimatedDuration);
            model.SentencePauseMs = 2000;
            Assert.AreEqual("00:03", model.EstimatedDuration);
            model.SentencePauseChance = 0;
            Assert.AreEqual("00:01", model.EstimatedDuration);
            model.SelectedPreset = "Natural";
            model.SourceText = "A prepared draft";
            Assert.IsFalse(model.HotkeysAvailable);
            Assert.IsTrue(model.PrimaryCommand.CanExecute(null), "Countdown start must work without global shortcuts.");
            Assert.IsFalse(model.StartInstruction.Contains(model.AppliedStartHotkey, StringComparison.Ordinal));
            hotkeys.RejectRegistration = false;
            model.ApplyHotkeysCommand.Execute(null);
            Assert.IsTrue(model.HotkeysAvailable);
            Assert.IsTrue(model.StartInstruction.Contains(model.AppliedStartHotkey, StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void DraftPreviewCountdownAndRecoveryWorkWithoutNativeInput()
    {
        var directory = Path.GetFullPath(Path.Combine(Path.GetTempPath(), $"SilentTyper-workflow-{Guid.NewGuid():N}"));
        Assert.AreEqual(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(directory));
        Directory.CreateDirectory(directory);
        try
        {
            var settings = new SettingsService(directory);
            var clock = new ManualClock();
            var injector = new FakeInjector();
            var targets = new FakeTargets();
            var guard = new FakeGuard();
            var monitor = new FakeMonitor();
            var hotkeys = new FakeHotkeys();
            using var model = new MainWindowViewModel(settings,
                _ => new DesktopServices(injector, targets, guard, monitor, new FakeCues(), hotkeys), clock);
            Dispatcher.UIThread.RunJobs();

            Assert.IsFalse(model.PrimaryCommand.CanExecute(null), "An empty draft cannot start.");
            model.SourceText = "Hello world.\nCafé 🙂";
            Assert.AreEqual(4, model.WordCount);
            Assert.AreEqual(19, model.CharacterCount);
            Assert.AreEqual(2, model.LineCount);
            Assert.AreEqual("Natural", model.SelectedPreset);
            model.ClearTextCommand.Execute(null);
            Assert.IsTrue(model.CanUndoDraftChange);
            model.UndoDraftCommand.Execute(null);
            Assert.AreEqual("Hello world.\nCafé 🙂", model.SourceText, "Undo must restore the exact draft.");
            model.ClearTextCommand.Execute(null);
            model.SourceText = "New text";
            Assert.IsFalse(model.UndoDraftCommand.CanExecute(null), "Undo must not overwrite text entered after clearing.");
            model.ImportDraft("Imported file contents");
            model.UndoDraftCommand.Execute(null);
            Assert.AreEqual("New text", model.SourceText, "Import undo must preserve the previous draft.");
            model.SourceText = "Hello world.\nCafé 🙂";
            model.Appearance = "Dark";
            Assert.AreEqual(Avalonia.Styling.ThemeVariant.Dark, model.SelectedThemeVariant);
            model.Appearance = "Invalid";
            Assert.AreEqual("Dark", model.Appearance);
            model.ShowSettingsCommand.Execute(null);
            Assert.IsTrue(model.IsSettingsView);

            model.SelectedPreset = "Thoughtful";
            Assert.AreEqual(42, model.WordsPerMinute);
            Assert.AreEqual(3, model.CorrectionPercent);
            Assert.AreEqual(70, model.WpmVariabilityPercent);
            model.WordsPerMinute = 51;
            Assert.AreEqual("Thoughtful", model.SelectedPreset);
            model.CorrectionPercent = 25;
            Assert.AreEqual("Custom", model.SelectedPreset);

            model.PreviewCommand.Execute(null);
            Assert.IsTrue(model.IsPreviewRunning);
            clock.Advance(TimeSpan.FromMinutes(1));
            model.CheckPreview();
            Assert.AreEqual(model.SourceText, model.PreviewText, "The preview must replay corrected text and Unicode exactly.");
            Assert.IsFalse(model.IsPreviewRunning);
            Assert.AreEqual(0, injector.SentCount, "A preview must never inject native input.");
            Assert.AreEqual(0, targets.CaptureCount);

            model.PrimaryCommand.Execute(null);
            Assert.IsTrue(model.IsDraftView, "Starting from another view brings the countdown into the draft workspace.");
            Assert.IsTrue(model.IsCountingDown);
            Assert.IsFalse(model.IsEditable);
            clock.Advance(TimeSpan.FromSeconds(4));
            model.CheckCountdown();
            Assert.AreEqual(1m, model.CountdownSeconds);
            Assert.AreEqual(0, targets.CaptureCount, "The destination is chosen only after the countdown.");
            model.Stop();
            clock.Advance(TimeSpan.FromSeconds(10));
            model.CheckCountdown();
            Assert.IsFalse(model.IsCountingDown);
            Assert.IsTrue(model.IsEditable);
            Assert.AreEqual(0, targets.CaptureCount, "A cancelled countdown cannot start later.");

            model.PrimaryCommand.Execute(null);
            hotkeys.Emit(HotkeyCommand.Pause);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(model.IsCountingDown, "Pause cancels a pending countdown.");

            model.PrimaryCommand.Execute(null);
            monitor.Suspend();
            clock.Advance(TimeSpan.FromSeconds(5));
            model.CheckCountdown();
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(model.IsCountingDown, "Wake must never start an armed run.");
            Assert.AreEqual(0, targets.CaptureCount);

            model.PrimaryCommand.Execute(null);
            clock.Advance(TimeSpan.FromSeconds(9));
            model.CheckCountdown();
            Assert.IsFalse(model.IsCountingDown, "A late UI tick must cancel rather than unexpectedly start.");
            Assert.AreEqual(0, targets.CaptureCount);

            model.PrimaryCommand.Execute(null);
            clock.Advance(TimeSpan.FromSeconds(5));
            model.CheckCountdown();
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(1, targets.CaptureCount);
            Assert.IsFalse(model.IsCountingDown);
            Assert.IsTrue(model.HasLiveSession);
            Assert.IsFalse(model.IsEditable);
            model.Stop();
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(model.IsEditable);
            Assert.IsTrue(model.HasRemainder);
            model.ResetCommand.Execute(null);
            Assert.AreEqual("00:00", model.ElapsedText);

            var previousStart = model.AppliedStartHotkey;
            model.StartHotkey = "Ctrl+Shift+F8";
            Assert.IsTrue(model.HotkeyChangesPending);
            Assert.AreEqual(previousStart, model.AppliedStartHotkey);
            hotkeys.RejectRegistration = true;
            model.ApplyHotkeysCommand.Execute(null);
            Assert.AreEqual(previousStart, model.AppliedStartHotkey, "A rejected edit must leave the applied shortcut active.");
            hotkeys.RejectRegistration = false;
            model.ApplyHotkeysCommand.Execute(null);
            Assert.AreEqual(OperatingSystem.IsMacOS() ? "Control+Shift+F8" : "Ctrl+Shift+F8", model.AppliedStartHotkey);
            Assert.IsFalse(model.HotkeyChangesPending);
            Assert.AreEqual(model.AppliedStartHotkey, settings.Load().StartHotkey);

            model.ResumeHotkey = model.StartHotkey;
            model.ApplyHotkeysCommand.Execute(null);
            Assert.IsTrue(model.HotkeyChangesPending);
            Assert.AreNotEqual(model.AppliedResumeHotkey, model.StartHotkey);
            model.ResumeHotkey = "Ctrl+Shift+F6";
            model.ApplyHotkeysCommand.Execute(null);
            Assert.AreEqual(OperatingSystem.IsMacOS() ? "Control+Shift+F6" : "Ctrl+Shift+F6", settings.Load().ResumeHotkey);

            model.SourceText = "A long test draft to pause and resume.";
            void Press(HotkeyCommand command)
            {
                hotkeys.Emit(command);
                Dispatcher.UIThread.RunJobs();
            }
            Press(HotkeyCommand.Resume);
            Assert.IsFalse(model.HasLiveSession);
            Press(HotkeyCommand.StartOrResume);
            Assert.AreEqual("Typing", model.StateLabel);
            Press(HotkeyCommand.Pause);
            Assert.AreEqual("Paused", model.StateLabel);
            Press(HotkeyCommand.StartOrResume);
            Assert.AreEqual("Paused", model.StateLabel);
            Press(HotkeyCommand.Resume);
            Assert.AreEqual("Typing", model.StateLabel);
            Press(HotkeyCommand.EmergencyStop);
            Assert.AreEqual("Stopped", model.StateLabel);
            model.SourceText = "a\r\nb\rc\t\U0001F468\u200D\U0001F469\u200D\U0001F466";
            Assert.AreEqual(7, model.CharacterCount);
            Assert.AreEqual(4, model.WordCount);
            Assert.AreEqual(3, model.LineCount);
            Assert.IsTrue(model.HasTabs);
            model.AutosaveDraft = true;
            model.SourceText = "A saved draft";
            model.ClearSavedDraftCommand.Execute(null);
            Assert.IsFalse(model.AutosaveDraft);
            Assert.AreEqual(string.Empty, settings.LoadDraft());
            Assert.AreEqual("A saved draft", model.SourceText, "Clearing the saved copy preserves the visible draft.");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    [DataRow("250 ms", 250)]
    [DataRow("0.5 s", 500)]
    [DataRow("1 s", 1000)]
    [DataRow("7.25 s", 7250)]
    [DataRow("0.001", 1)]
    [DataRow(null, 3000)]
    [DataRow(null, 5000)]
    [DataRow(null, 10000)]
    public void CountdownCapturesDestinationAtExactDeadline(string? custom, int ms)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new ManualClock();
            var targets = new FakeTargets();
            using var model = new MainWindowViewModel(new SettingsService(directory.FullName),
                _ => new DesktopServices(new FakeInjector(), targets, new FakeGuard(), new FakeMonitor(),
                    new FakeCues(), new FakeHotkeys()), clock);
            model.SourceText = "One. Two.";
            if (custom is null) model.SelectedDelay = ms / 1000;
            else model.CustomDelayText = custom;
            model.PrimaryCommand.Execute(null);
            Assert.AreEqual(ms / 1000m, model.CountdownSeconds);
            clock.Advance(TimeSpan.FromMilliseconds(ms - 1));
            model.CheckCountdown();
            Assert.AreEqual(0, targets.CaptureCount);
            clock.Advance(TimeSpan.FromMilliseconds(1));
            model.CheckCountdown();
            Assert.AreEqual(1, targets.CaptureCount);
            model.Stop();
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void InvalidInputCannotStartAndPresetPreservesCustomDelay()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            MainWindowViewModel Create() => new(new SettingsService(directory.FullName),
                _ => new DesktopServices(new FakeInjector(), new FakeTargets(), new FakeGuard(), new FakeMonitor(),
                    new FakeCues(), new FakeHotkeys()), new ManualClock());
            using (var model = Create())
            {
                model.SourceText = "One. Two.";
                model.CustomDelayText = "7.25 s";
                foreach (var bad in new[] { "0", "-2", "0.0009", "3601", "ms", "1.1 ms", "1e3", "" })
                {
                    model.CustomDelayText = bad;
                    Assert.IsTrue(model.InvalidDelay, bad);
                    model.PrimaryCommand.Execute(null);
                    Assert.IsFalse(model.IsCountingDown);
                }
                model.SelectedDelay = 3;
                Assert.IsFalse(model.InvalidDelay);
            }
            using var restored = Create();
            Assert.AreEqual(3, restored.SelectedDelay);
            Assert.AreEqual("7.25", restored.CustomDelayText);
            restored.UseCustomDelay();
            Assert.AreEqual(7.25m, restored.StartDelaySeconds);
        }
        finally { directory.Delete(true); }
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Advance(TimeSpan time) => _timestamp += time.Ticks;
    }

    private sealed class FakeInjector : IInputInjector
    {
        public int SentCount { get; private set; }
        public InjectionResult PrepareForSession() => InjectionResult.Ok;
        public InjectionResult Inject(InputAction action)
        {
            SentCount++;
            return InjectionResult.Ok;
        }
    }

    private sealed class FakeTargets : IForegroundTargetService
    {
        public int CaptureCount { get; private set; }
        public TargetDescriptor CaptureCurrentTarget()
        {
            CaptureCount++;
            return new("test", 1, "Test", "Test destination");
        }
        public bool IsCurrent(TargetDescriptor target) => true;
        public bool StillExists(TargetDescriptor target) => true;
    }

    private sealed class FakeGuard : IPhysicalInputGuard
    {
#pragma warning disable CS0067
        public event EventHandler? UnexpectedInput;
#pragma warning restore CS0067
        public bool IsActive { get; private set; }
        public bool Start() => IsActive = true;
        public void Stop() => IsActive = false;
        public void Dispose() { }
    }

    private sealed class FakeMonitor : ISystemSessionMonitor
    {
        public event EventHandler? Suspending;
        public void Suspend() => Suspending?.Invoke(this, EventArgs.Empty);
        public void Dispose() { }
    }

    private sealed class FakeHotkeys : IGlobalHotkeyService
    {
        public event EventHandler<HotkeyCommand>? CommandPressed;
        public bool RejectRegistration { get; set; }
        public bool Register(IReadOnlyDictionary<HotkeyCommand, HotkeyGesture> hotkeys, out string errorMessage)
        {
            errorMessage = RejectRegistration ? "That shortcut is unavailable." : string.Empty;
            return !RejectRegistration;
        }
        public void Emit(HotkeyCommand command) => CommandPressed?.Invoke(this, command);
        public void Dispose() { }
    }

    private sealed class FakeCues : IStatusCueService
    {
        public bool Enabled { get; set; }
        public void Started() { }
        public void Paused() { }
        public void Completed() { }
        public void Stopped() { }
        public void Error() { }
    }
}
