using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SilentTyper.App.Services;
using SilentTyper.Core;

namespace SilentTyper.Platform.Windows.Tests;

[TestClass]
public sealed class SettingsServiceTests
{
    [TestMethod]
    public void CancelledBackgroundSavesCannotRecreateDeletedDraftOrOverwriteSettings()
    {
        using var fixture = new SettingsFixture();
        fixture.Service.Save(new AppSettings { WordsPerMinute = 95 });
        fixture.Service.SaveDraft("Draft to forget");
        fixture.Service.DeleteDraft();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        fixture.Service.SaveDraft("Stale background draft", cancelled.Token);
        fixture.Service.Save(new AppSettings { WordsPerMinute = 10 }, cancelled.Token);

        Assert.AreEqual(string.Empty, fixture.Service.LoadDraft());
        Assert.AreEqual(95, fixture.Service.Load().WordsPerMinute);
    }

    [TestMethod]
    public void PreviousSchemaKeepsCustomTypingSettingsAndDraftPreferences()
    {
        using var fixture = new SettingsFixture();
        fixture.Service.Save(new AppSettings
        {
            SchemaVersion = 6, WordsPerMinute = 137, CorrectionPercent = 7,
            WpmVariabilityPercent = 58, AutosaveDraft = true, SoundsEnabled = false
        });

        var settings = fixture.Service.Load();

        Assert.AreEqual(AppSettings.CurrentSchemaVersion, settings.SchemaVersion);
        Assert.AreEqual(137, settings.WordsPerMinute);
        Assert.AreEqual(7, settings.CorrectionPercent);
        Assert.AreEqual(58, settings.WpmVariabilityPercent);
        Assert.IsTrue(settings.AutosaveDraft);
        Assert.IsFalse(settings.SoundsEnabled);
        Assert.IsFalse(settings.MinimizeToTray);
    }

    [TestMethod]
    public void SettingsRoundTripPreservesEveryActiveTypingOption()
    {
        using var fixture = new SettingsFixture();
        var expected = new AppSettings
        {
            StartDelaySeconds = 3,
            LastCustomDelaySeconds = 7.25m,
            UseExactInterval = true,
            ExactIntervalMs = 501,
            WordsPerMinute = 175,
            TimingMode = TimingMode.HumanLike,
            CorrectionPercent = 14,
            WpmVariabilityPercent = 63,
            SoundsEnabled = false,
            AutosaveDraft = true,
            MinimizeToTray = true,
            Appearance = "Dark",
            StartHotkey = "Ctrl+Shift+F8",
            PauseHotkey = "Ctrl+Shift+F9",
            StopHotkey = "Ctrl+Shift+F10"
        };

        fixture.Service.Save(expected);
        var actual = fixture.Service.Load();

        Assert.AreEqual(expected.StartDelaySeconds, actual.StartDelaySeconds);
        Assert.AreEqual(expected.LastCustomDelaySeconds, actual.LastCustomDelaySeconds);
        Assert.AreEqual(expected.UseExactInterval, actual.UseExactInterval);
        Assert.AreEqual(expected.ExactIntervalMs, actual.ExactIntervalMs);
        Assert.AreEqual(expected.WordsPerMinute, actual.WordsPerMinute);
        Assert.AreEqual(expected.TimingMode, actual.TimingMode);
        Assert.AreEqual(expected.CorrectionPercent, actual.CorrectionPercent);
        Assert.AreEqual(expected.WpmVariabilityPercent, actual.WpmVariabilityPercent);
        Assert.AreEqual(expected.SoundsEnabled, actual.SoundsEnabled);
        Assert.AreEqual(expected.AutosaveDraft, actual.AutosaveDraft);
        Assert.AreEqual(expected.MinimizeToTray, actual.MinimizeToTray);
        Assert.AreEqual(expected.Appearance, actual.Appearance);
        Assert.AreEqual(expected.StartHotkey, actual.StartHotkey);
        Assert.AreEqual(expected.PauseHotkey, actual.PauseHotkey);
        Assert.AreEqual(expected.StopHotkey, actual.StopHotkey);
    }

    [TestMethod]
    public void AppearanceMigrationKeepsExistingOptionsAndRepairsUnknownTheme()
    {
        using var fixture = new SettingsFixture();
        fixture.Service.Save(new AppSettings { SchemaVersion = 7, Appearance = "Unknown", WordsPerMinute = 92 });
        var migrated = fixture.Service.Load();
        Assert.AreEqual("Light", migrated.Appearance);
        Assert.AreEqual(92, migrated.WordsPerMinute);
        Assert.AreEqual(AppSettings.CurrentSchemaVersion, migrated.SchemaVersion);
    }

    [TestMethod]
    public void SchemaFiveRepairsTheLegacyDevelopmentStartShortcut()
    {
        using var fixture = new SettingsFixture();
        var legacy = new AppSettings
        {
            SchemaVersion = 4,
            StartHotkey = "Ctrl+Alt+7"
        };
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };
        File.WriteAllText(Path.Combine(fixture.Directory, "settings.json"), JsonSerializer.Serialize(legacy, options));

        var migrated = fixture.Service.Load();

        Assert.AreEqual(AppSettings.CurrentSchemaVersion, migrated.SchemaVersion);
        Assert.AreEqual(HotkeyGesture.StartDefault.ToString(), migrated.StartHotkey);
    }

    [TestMethod]
    public void DraftCanBeSavedLoadedAndDeletedWithoutAffectingSettings()
    {
        using var fixture = new SettingsFixture();
        fixture.Service.Save(new AppSettings { WordsPerMinute = 145 });

        fixture.Service.SaveDraft("Private local draft 🙂");
        Assert.AreEqual("Private local draft 🙂", fixture.Service.LoadDraft());
        fixture.Service.DeleteDraft();

        Assert.AreEqual(string.Empty, fixture.Service.LoadDraft());
        Assert.AreEqual(145, fixture.Service.Load().WordsPerMinute);
    }

    private sealed class SettingsFixture : IDisposable
    {
        public SettingsFixture()
        {
            Directory = Path.Combine(Path.GetTempPath(), $"SilentTyper-settings-tests-{Guid.NewGuid():N}");
            System.IO.Directory.CreateDirectory(Directory);
            Service = new SettingsService(Directory);
        }

        public string Directory { get; }
        public SettingsService Service { get; }

        public void Dispose()
        {
            if (System.IO.Directory.Exists(Directory))
            {
                System.IO.Directory.Delete(Directory, true);
            }
        }
    }
}
