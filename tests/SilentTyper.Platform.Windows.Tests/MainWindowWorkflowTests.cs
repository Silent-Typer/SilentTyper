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
    }

    [TestMethod]
    public void ReopeningAndCheckingPermissionNeverRequestsAccess()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var permissions = new TestPermissions { HasRequiredPermissions = true };
            for (int launch = 0; launch < 2; launch++)
            {
                using var model = new MainWindowViewModel(new SettingsService(directory.FullName),
                    _ => new DesktopServices(new FakeInjector(), new FakeTargets(), new FakeGuard(), new FakeMonitor(),
                        new FakeCues(), new FakeHotkeys(), permissions), new ManualClock());
                Assert.IsFalse(model.NeedsPermission);
                Assert.AreEqual("Typing access granted", model.AccessHeading);
                permissions.HasRequiredPermissions = false;
                model.CheckPermissionCommand.Execute(null);
                Assert.IsTrue(model.NeedsPermission);
                Assert.AreEqual("Typing access needed", model.AccessHeading);
                permissions.HasRequiredPermissions = true;
                model.CheckPermissionCommand.Execute(null);
                Assert.IsFalse(model.NeedsPermission);
                Assert.IsFalse(permissions.Requested);
            }
        }
        finally { directory.Delete(true); }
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
            model.PrimaryCommand.Execute(null);
            Assert.IsFalse(model.IsCountingDown);
            Assert.IsTrue(model.StatusText.Contains("Global Stop"));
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
            model.ClearRecovery();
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

    [TestMethod]
    public void ClearingProgressWinsOverQueuedWrites()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(directory.FullName);
            for (var i = 1; i < 100; i++)
                settings.SaveProgress(new RecoveryPoint("draft", i), immediately: false);
            settings.SaveProgress(new RecoveryPoint("draft", 100), immediately: true);
            Assert.AreEqual(100, settings.ReadLocal<RecoveryPoint>("recovery.json")!.Completed);
            settings.SaveProgress(new RecoveryPoint("draft", 101), immediately: false);
            settings.SaveProgress(null, immediately: true);
            Assert.IsNull(settings.ReadLocal<RecoveryPoint>("recovery.json"));
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void CustomChoiceSurvivesPresetValuesProfilesAndRestart()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(directory.FullName);
            using (var model = Workspace(settings))
            {
                Assert.AreEqual(1, model.DelayChoice);
                model.DelayChoice = 3;
                Assert.IsFalse(model.InvalidDelay);
                foreach (var input in new[] { "3", "5", "10", "5.25", "5000 ms" })
                {
                    model.CustomDelayText = input;
                    Assert.IsTrue(model.IsCustomDelay);
                    Assert.IsNull(model.SelectedDelay);
                    Assert.AreEqual(3, model.DelayChoice);
                }
                Assert.AreEqual(5m, model.StartDelaySeconds);
                model.ProfileName = "Five";
                model.SaveProfile(false);
                model.DelayChoice = 0;
                Assert.IsFalse(model.IsCustomDelay);
                StringAssert.Contains(model.CountdownAction, "3 s");
                model.ApplyProfile();
                Assert.IsTrue(model.IsCustomDelay);
                Assert.AreEqual(5m, model.StartDelaySeconds);
            }
            using var restored = Workspace(settings);
            Assert.AreEqual(3, restored.DelayChoice);
            Assert.AreEqual("5", restored.CustomDelayText);
            restored.CustomDelayText = "250 ms";
            StringAssert.Contains(restored.CountdownAction, "250 ms");
            restored.DelayChoice = 2;
            Assert.AreEqual(10m, restored.StartDelaySeconds);
            restored.DelayChoice = 3;
            Assert.AreEqual(0.25m, restored.StartDelaySeconds);
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void DelayUnitConvertsExactValuesAndValidatesBareNumbers()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(directory.FullName));
            model.DelayChoice = 3;
            model.DelayUnit = 1;
            Assert.AreEqual("5000", model.CustomDelayText);
            model.CustomDelayText = "250";
            Assert.AreEqual(0.25m, model.StartDelaySeconds);
            model.DelayUnit = 0;
            Assert.AreEqual("0.25", model.CustomDelayText);
            model.CustomDelayText = "7.25";
            model.DelayUnit = 1;
            Assert.AreEqual("7250", model.CustomDelayText);
            Assert.AreEqual(7.25m, model.StartDelaySeconds);
            model.CustomDelayText = "0.5";
            Assert.IsTrue(model.InvalidDelay);
            model.DelayUnit = 0;
            Assert.IsFalse(model.InvalidDelay);
            Assert.AreEqual(0.5m, model.StartDelaySeconds);
            model.CustomDelayText = "1 ms";
            Assert.AreEqual(1, model.DelayUnit);
            Assert.AreEqual(0.001m, model.StartDelaySeconds);
            model.CustomDelayText = "3600001";
            Assert.IsTrue(model.InvalidDelay);
            model.CustomDelayText = "3600000";
            Assert.AreEqual(3600m, model.StartDelaySeconds);
        }
        finally { directory.Delete(true); }
    }

    private static MainWindowViewModel Workspace(SettingsService settings) => new(settings,
        _ => new DesktopServices(new FakeInjector(), new FakeTargets(), new FakeGuard(), new FakeMonitor(),
            new FakeCues(), new FakeHotkeys()), new ManualClock());

    [TestMethod]
    public void ProfilesSurviveRestartWithoutSavingDraftOrShortcuts()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(directory.FullName);
            using (var model = Workspace(settings))
            {
                model.SourceText = "Private draft";
                model.ProfileName = " ";
                model.SaveProfile(false);
                Assert.AreEqual(0, model.Profiles.Count);
                model.WordsPerMinute = 137;
                model.UseExactInterval = true;
                model.ExactIntervalMs = 501;
                model.SentencePauseMs = 345;
                model.SentencePauseChance = 73;
                model.WpmVariabilityPercent = 38;
                model.CorrectionPercent = 14;
                model.CustomDelayText = "250 ms";
                model.ProfileName = "  Research  ";
                model.SaveProfile(false);
                model.ProfileName = "research";
                model.SaveProfile(false);
                Assert.AreEqual(1, model.Profiles.Count);
                model.SelectedPreset = "Constant";
                model.SelectedDelay = 10;
                model.ProfileName = "Even";
                model.SaveProfile(false);
                model.WordsPerMinute = 122;
                model.SaveProfile(true);
            }
            var json = File.ReadAllText(Path.Combine(directory.FullName, "profiles.json"));
            Assert.IsFalse(json.Contains("Private draft") || json.Contains("Hotkey"));
            using (var model = Workspace(settings))
            {
                Assert.AreEqual(2, model.Profiles.Count);
                model.SourceText = "New draft";
                model.SelectedProfile = model.Profiles[0];
                model.ApplyProfile();
                Assert.AreEqual("Research", model.SelectedProfile.Name);
                Assert.AreEqual(137, model.WordsPerMinute);
                Assert.IsTrue(model.UseExactInterval);
                Assert.AreEqual(501, model.ExactIntervalMs);
                Assert.AreEqual(345, model.SentencePauseMs);
                Assert.AreEqual(73, model.SentencePauseChance);
                Assert.AreEqual(38, model.WpmVariabilityPercent);
                Assert.AreEqual(14, model.CorrectionPercent);
                Assert.AreEqual(0.25m, model.StartDelaySeconds);
                Assert.AreEqual("New draft", model.SourceText);
                model.DeleteProfile();
                Assert.AreEqual(2, model.Profiles.Count);
                model.DeleteProfile();
                model.ApplyProfile();
                Assert.IsFalse(model.UseExactInterval);
                Assert.AreEqual(122, model.WordsPerMinute);
                Assert.AreEqual(10m, model.StartDelaySeconds);
            }
            using var reopened = Workspace(settings);
            Assert.AreEqual(1, reopened.Profiles.Count);
            Assert.AreEqual("Even", reopened.Profiles[0].Name);
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void RecoveryChecksDraftIdentityAndPreservesGraphemesAndUndo()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(directory.FullName);
            settings.Save(new AppSettings { AutosaveDraft = true });
            const string draft = "A👋🏽\r\ne\u0301nd";
            settings.SaveDraft(draft);
            var point = new RecoveryPoint(RecoveryPoint.Identify(draft), 3);
            settings.WriteLocal("recovery.json", point);
            using (var model = Workspace(settings))
            {
                Assert.IsTrue(model.HasRecovery);
                model.StartOrResume();
                model.PrimaryCommand.Execute(null);
                Assert.IsFalse(model.HasLiveSession);
                model.RecoverRemaining();
                Assert.AreEqual("e\u0301nd", model.SourceText);
                Assert.IsFalse(model.HasRecovery);
                model.UndoDraftCommand.Execute(null);
                Assert.AreEqual(draft, model.SourceText);
            }
            settings.WriteLocal("recovery.json", point);
            settings.SaveDraft("Different text");
            using var restored = Workspace(settings);
            Assert.IsFalse(restored.HasRecovery);
            Assert.IsNull(settings.ReadLocal<RecoveryPoint>("recovery.json"));
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void PausingAndStoppingRetainOnlyOptedInCheckpoints()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(directory.FullName);
            using var model = Workspace(settings);
            model.SourceText = "Capital letters. More words.";
            model.SelectedPreset = "Constant";
            model.UseExactInterval = true;
            model.ExactIntervalMs = 35;
            foreach (var enabled in new[] { false, true })
            {
                model.AutosaveDraft = enabled;
                model.StartOrResume();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (model.ProgressPercent == 0 && watch.ElapsedMilliseconds < 1500)
                {
                    Thread.Sleep(5);
                    Dispatcher.UIThread.RunJobs();
                }
                model.PauseCommand.Execute(null);
                Assert.AreEqual("Paused", model.StateLabel);
                var point = settings.ReadLocal<RecoveryPoint>("recovery.json");
                Assert.AreEqual(enabled, point is { Completed: > 0 });
                model.Stop();
                Assert.IsTrue(model.HasRecovery);
                Assert.AreEqual(enabled, settings.ReadLocal<RecoveryPoint>("recovery.json") != null);
                model.ClearRecovery();
                Assert.IsNull(settings.ReadLocal<RecoveryPoint>("recovery.json"));
            }
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void DurationIncludesPausesAndRejectsImpossibleRequests()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            model.SourceText = "A. B.";
            model.SelectedPreset = "Constant";
            model.SentencePauseMs = 2000;
            model.SentencePauseChance = 100;
            model.FitDuration(4);
            Assert.AreEqual(30, model.WordsPerMinute);
            Assert.AreEqual("00:04", model.EstimatedDuration);
            model.FitDuration(1);
            Assert.AreEqual(30, model.WordsPerMinute);
            Assert.IsTrue(model.DurationFeedback.Contains("Choose"));
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void FullPreviewPausesChangesRateAndRestartsWithoutInjection()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new ManualClock();
            var injector = new FakeInjector();
            using var model = new MainWindowViewModel(new SettingsService(dir.FullName),
                _ => new DesktopServices(injector, new FakeTargets(), new FakeGuard(), new FakeMonitor(),
                    new FakeCues(), new FakeHotkeys()), clock);
            model.SelectedPreset = "Constant";
            model.WordsPerMinute = 60;
            model.SourceText = new string('x', 150);
            model.PreviewCommand.Execute(null);
            clock.Advance(TimeSpan.FromSeconds(1));
            model.CheckPreview();
            Assert.AreEqual(5, model.PreviewText.Length);
            model.PreviewCommand.Execute(null);
            clock.Advance(TimeSpan.FromMinutes(3));
            model.ChangeRate(4);
            model.PreviewCommand.Execute(null);
            clock.Advance(TimeSpan.FromSeconds(1));
            model.CheckPreview();
            Assert.AreEqual(25, model.PreviewText.Length);
            model.RestartPreview();
            clock.Advance(TimeSpan.FromSeconds(8));
            model.CheckPreview();
            Assert.AreEqual(model.SourceText, model.PreviewText);
            Assert.AreEqual(0, injector.SentCount);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void PrivateSessionLeavesStoredDraftUntouchedAndPreferencesSurvive()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var service = new SettingsService(dir.FullName);
            using (var model = Workspace(service))
            {
                model.SourceText = "saved";
                model.AutosaveDraft = true;
                model.PrivateSession = true;
                model.SourceText = "sensitive";
                model.EditorSize = 24;
                model.FloatingControls = true;
                model.KeepSpeed = true;
                model.StrictProtection = false;
                model.WordsPerMinute = 64;
                model.SelectedPreset = "Fluent";
                Assert.AreEqual(64, model.WordsPerMinute);
            }
            using var next = Workspace(service);
            Assert.AreEqual("saved", next.SourceText);
            Assert.AreEqual(24, next.EditorSize);
            Assert.IsTrue(next.FloatingControls && next.KeepSpeed);
            Assert.IsFalse(next.StrictProtection);
            Assert.IsFalse(next.PrivateSession);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void ProfileExchangeContainsConfigurationOnly()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            model.SourceText = "private draft";
            model.ProfileName = "Personal name";
            model.SaveProfile(false);
            model.ChangeProfile("Favorite");
            Assert.AreEqual(1, model.Favorites.Count());
            var json = model.ExportProfile();
            Assert.IsFalse(json.Contains("Personal") || json.Contains("private") || json.Contains("Hotkey"));
            model.ProfileName = "Second";
            model.ChangeProfile("Duplicate");
            model.ProfileName = "New";
            model.ChangeProfile("Rename");
            Assert.AreEqual("New", model.SelectedProfile!.Name);
            model.ImportProfile(json);
            model.ImportProfile("{}");
            Assert.AreEqual(3, model.Profiles.Count);
            model.ApplyProfile();
            model.WordsPerMinute++;
            Assert.IsTrue(model.StyleLabel.EndsWith("•"));
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void SelectedTextAndRecoveryKeepTheEditableDraftSeparate()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new ManualClock();
            var keys = new FakeHotkeys();
            using var model = new MainWindowViewModel(new SettingsService(dir.FullName),
                _ => new DesktopServices(new FakeInjector(), new FakeTargets(), new FakeGuard(), new FakeMonitor(),
                    new FakeCues(), keys), clock);
            model.SourceText = "prefix 👋🏽e\u0301nd suffix";
            model.TypeSelection("👋🏽e\u0301nd");
            keys.Emit(HotkeyCommand.EmergencyStop);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(model.HasLiveSession);
            model.TypeSelection("👋🏽e\u0301nd");
            clock.Advance(TimeSpan.FromSeconds(5));
            model.CheckCountdown();
            model.Stop();
            model.RecoveryOffset = 1;
            model.SourceText += " edit";
            Assert.AreEqual("e\u0301nd", model.RemainingDraft);
            model.RecoverRemaining();
            Assert.AreEqual("e\u0301nd", model.SourceText);
            model.UndoDraftCommand.Execute(null);
            Assert.AreEqual("prefix 👋🏽e\u0301nd suffix edit", model.SourceText);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void NewCountdownCannotResurrectDismissedStop()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            model.SourceText = "a repeated session";
            model.StartOrResume();
            model.Stop();
            Assert.IsTrue(model.HasRecovery);
            model.ClearRecovery();
            model.PrimaryCommand.Execute(null);
            model.CancelCountdown();
            Assert.IsFalse(model.HasRecovery);
            Assert.AreEqual("Ready", model.StateLabel);
            model.StartOrResume();
            Assert.IsTrue(model.IsTyping);
            model.Stop();
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void SavedPositionFollowsMatchingPublicDraftOnly()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var service = new SettingsService(dir.FullName);
            using (var model = Workspace(service))
            {
                model.SourceText = "my draft";
                model.AutosaveDraft = true;
                model.RememberPosition(3, 145);
                model.PrivateSession = true;
                model.RememberPosition(1, 14);
            }
            using var next = Workspace(service);
            Assert.AreEqual(3, next.RestoredPosition!.Caret);
            Assert.AreEqual(145d, next.RestoredPosition.Scroll);
            next.SourceText = "different";
            Assert.IsNull(next.RestoredPosition);
            next.ClearSavedDraftCommand.Execute(null);
            Assert.IsFalse(File.Exists(Path.Combine(dir.FullName, "position.json")));
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void EditingAfterStopPreservesOriginalAcrossRestart()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var service = new SettingsService(dir.FullName);
            using (var model = Workspace(service))
            {
                model.SourceText = "original";
                model.AutosaveDraft = true;
                model.StartOrResume();
                model.Stop();
                model.SourceText = "edited";
            }
            using var next = Workspace(service);
            Assert.IsTrue(next.HasRecovery);
            Assert.AreEqual("original", next.OriginalDraft);
            Assert.AreEqual("edited", next.SourceText);
            next.RecoveryOffset = 2;
            next.RecoverRemaining();
            Assert.AreEqual("iginal", next.SourceText);
            next.UndoDraftCommand.Execute(null);
            Assert.AreEqual("edited", next.SourceText);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void RelaxedModeStillRequiresConfirmationBeforeUnprotectedTyping()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new ManualClock();
            var injector = new FakeInjector();
            using var model = new MainWindowViewModel(new SettingsService(dir.FullName),
                _ => new DesktopServices(injector, new FakeTargets(), new FakeGuard { Available = false },
                    new FakeMonitor(), new FakeCues(), new FakeHotkeys()), clock);
            model.StrictProtection = false;
            model.SourceText = "test";
            model.StartOrResume();
            Assert.IsTrue(model.GuardUnavailable);
            Assert.AreEqual(0, injector.SentCount);
            model.RetryWithoutGuard();
            Assert.IsTrue(model.IsCountingDown);
            model.CancelCountdown();
            model.StartOrResume();
            Assert.IsTrue(model.GuardUnavailable);
            Assert.AreEqual(0, injector.SentCount);
        }
        finally { dir.Delete(true); }
    }

    private static string Release(string version) => System.Text.Json.JsonSerializer.Serialize(new
    {
        tag_name = "v" + version, draft = false, prerelease = false,
        assets = new[] { new { name = $"SilentTyper-{version}-{GitHubUpdates.Platform}.tar.gz",
            digest = "sha256:" + new string('a', 64), size = 1024 } }
    });

    private sealed class FeedHandler : HttpMessageHandler
    {
        public int Calls;
        public string Markdown = Release("4.0.0");
        public bool Offline;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual(GitHubUpdates.Latest, request.RequestUri!.AbsoluteUri);
            Assert.IsNull(request.Content);
            Assert.IsNull(request.Headers.Authorization);
            if (Offline) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(Markdown) });
        }
    }

    [TestMethod]
    public void PublicReadmeSelectsStableNumericPlatformVersionOnly()
    {
        const string links = """
            [Mac](3.1.9/Downloads/SilentTyper-3.1.9-osx-arm64.zip)
            [Windows](4.0.0/Downloads/SilentTyper-4.0.0-win-x64.zip)
            [Mac](3.1.11/Downloads/SilentTyper-3.1.11-osx-arm64.zip)
            [Wrong](9.0.0/Downloads/SilentTyper-9.0.1-osx-arm64.zip)
            [External](https://example.org/8.0.0/Downloads/SilentTyper-8.0.0-osx-arm64.zip)
            [Beta](7.0.0-beta/Downloads/SilentTyper-7.0.0-beta-osx-arm64.zip)
            """;
        var mac = GitHubUpdates.Parse(links, "osx-arm64");
        Assert.AreEqual(new Version(3, 1, 11), mac.Version);
        Assert.AreEqual(GitHubUpdates.Root + "3.1.11/Downloads/SilentTyper-3.1.11-osx-arm64.zip", mac.Download.AbsoluteUri);
        Assert.AreEqual(new Version(4, 0, 0), GitHubUpdates.Parse(links, "win-x64").Version);
        Assert.ThrowsExactly<InvalidDataException>(() => GitHubUpdates.Parse("[fake](file:///tmp/update.zip)", "win-x64"));
    }

    [TestMethod]
    public void StartupAndSessionChecksIgnorePreviewCancellationAndPause()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            var feed = new FeedHandler();
            model.StartUpdateChecks(new HttpClient(feed));
            Assert.AreEqual(1, feed.Calls);
            Assert.IsTrue(model.HasUpdate);
            model.SourceText = "private";
            model.PreviewCommand.Execute(null);
            model.DismissPreviewCommand.Execute(null);
            model.PrimaryCommand.Execute(null);
            model.CancelCountdown();
            model.StartOrResume();
            model.PauseCommand.Execute(null);
            Assert.AreEqual(1, feed.Calls);
            model.Stop();
            Assert.AreEqual(2, feed.Calls);
            model.ResetCommand.Execute(null);
            model.SourceText = "a";
            model.SelectedPreset = "Constant";
            model.WordsPerMinute = 250;
            model.StartOrResume();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!model.Finished && timer.ElapsedMilliseconds < 2000)
            {
                Thread.Sleep(5);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.IsTrue(model.Finished);
            Assert.AreEqual(3, feed.Calls);
            Assert.AreEqual("a", model.SourceText);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public async Task OptOutPersistsAndOlderOrBrokenFeedsNeverOfferDowngrades()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var settings = new SettingsService(dir.FullName);
            using (var first = Workspace(settings)) first.AutomaticChecks = false;
            using var model = Workspace(settings);
            var feed = new FeedHandler { Offline = true };
            model.StartUpdateChecks(new HttpClient(feed));
            Assert.AreEqual(0, feed.Calls);
            await model.CheckUpdatesAsync();
            Assert.IsFalse(model.HasUpdate);
            Assert.IsTrue(model.CanCheckUpdates);
            feed.Offline = false;
            foreach (var version in new[] { "3.1.11", GitHubUpdates.Installed.ToString() })
            {
                feed.Markdown = Release(version);
                await model.CheckUpdatesAsync();
                Assert.IsFalse(model.HasUpdate);
                Assert.IsNull(model.DownloadUri);
            }
            Assert.AreEqual(3, feed.Calls);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public async Task EveryDownloadRequiresAFreshYesToTheCurrentOffer()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            var feed = new FeedHandler();
            var opened = new List<Uri>();
            void Answer(bool yes) { if (model.AnswerUpdate(yes) is { } b) opened.Add(b.Download); }
            model.StartUpdateChecks(new HttpClient(feed));
            Assert.IsTrue(model.ShowUpdateOffer);
            Answer(false);
            Assert.IsFalse(model.ShowUpdateOffer);
            Answer(true);
            Assert.AreEqual(0, opened.Count);
            await model.CheckUpdatesAsync();
            Assert.IsFalse(model.ShowUpdateOffer);
            Assert.IsTrue(model.HasUpdate);
            Answer(true);
            Answer(true);
            Assert.AreEqual(1, opened.Count);
            Assert.AreEqual(GitHubUpdates.Releases + $"v4.0.0/SilentTyper-4.0.0-{GitHubUpdates.Platform}.tar.gz", opened[0].AbsoluteUri);
            feed.Markdown = feed.Markdown.Replace("4.0.0", "4.0.1");
            await model.CheckUpdatesAsync();
            Assert.IsTrue(model.ShowUpdateOffer);
            model.SourceText = "draft";
            model.PrimaryCommand.Execute(null);
            Assert.IsFalse(model.ShowUpdateOffer);
            Answer(true);
            model.CancelCountdown();
            Assert.IsTrue(model.ShowUpdateOffer);
            Assert.AreEqual(1, opened.Count);
            feed.Offline = true;
            await model.CheckUpdatesAsync();
            Answer(true);
            Assert.AreEqual(1, opened.Count);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public async Task DeclineNeverStagesAndFailedInstallNeedsFreshConsent()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var model = Workspace(new SettingsService(dir.FullName));
            model.StartUpdateChecks(new HttpClient(new FeedHandler()));
            model.SourceText = "Keep my text";
            int attempts = 0;
            bool locked = false;
            Task Fail(PublishedBuild build, CancellationToken token)
            {
                attempts++;
                locked = model.Installing && !model.IsEditable && !model.CanCheckUpdates && !model.HasUpdate;
                return Task.FromException(new InvalidDataException());
            }
            Assert.IsFalse(await model.ApplyUpdateAsync(false, Fail));
            Assert.AreEqual(0, attempts);
            await model.CheckUpdatesAsync();
            Assert.IsFalse(await model.ApplyUpdateAsync(true, Fail));
            Assert.IsTrue(locked);
            Assert.IsTrue(model.IsEditable && model.CanCheckUpdates);
            Assert.AreEqual("Keep my text", model.SourceText);
            Assert.IsFalse(await model.ApplyUpdateAsync(true, Fail));
            Assert.AreEqual(1, attempts);
        }
        finally { dir.Delete(true); }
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
        public bool Available = true;
        public bool Start() => IsActive = Available;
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
