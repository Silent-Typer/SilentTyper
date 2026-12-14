using System.Text.Json.Serialization;
using SilentTyper.Core;

namespace SilentTyper.App.Services;

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 8;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public decimal StartDelaySeconds { get; set; } = 5;
    public bool UseCustomStartDelay { get; set; }
    public decimal? LastCustomDelaySeconds { get; set; }
    public bool UseExactInterval { get; set; }
    public int ExactIntervalMs { get; set; } = 250;
    public int WordsPerMinute { get; set; } = 60;
    public TimingMode TimingMode { get; set; } = TimingMode.HumanLike;
    public int CorrectionPercent { get; set; } = 2;
    public int? SentencePauseMs { get; set; }
    public int? SentencePauseChance { get; set; }
    public int WpmVariabilityPercent { get; set; } = 45;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CorrectionLevel? CorrectionLevel { get; set; }
    public bool NotifyOnCompletion { get; set; }
    public bool HideKeyWarnings { get; set; }
    public bool AutomaticChecks { get; set; } = true;
    public bool WelcomeSeen { get; set; }
    public bool StrictProtection { get; set; } = true;
    public bool KeepSpeed { get; set; }
    public bool FloatingControls { get; set; }
    public int EditorSize { get; set; } = 19;
    public bool SoundsEnabled { get; set; } = true;
    public bool AutosaveDraft { get; set; }
    public bool MinimizeToTray { get; set; }
    public string Appearance { get; set; } = "Dark";
    public string StartHotkey { get; set; } = HotkeyGesture.StartDefault.ToString();
    public string ResumeHotkey { get; set; } = HotkeyGesture.ResumeDefault.ToString();
    public string PauseHotkey { get; set; } = HotkeyGesture.PauseDefault.ToString();
    public string StopHotkey { get; set; } = HotkeyGesture.StopDefault.ToString();
}
