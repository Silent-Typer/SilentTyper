using System.Text.Json;
using System.Text.Json.Serialization;
using SilentTyper.Core;

namespace SilentTyper.App.Services;

public sealed partial class SettingsService
{
    private readonly object _ioSync = new();
    private readonly string _directory;
    private readonly string _settingsPath;
    private readonly string _draftPath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsService() : this(GetDefaultDirectory())
    {
    }

    public SettingsService(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
        _settingsPath = Path.Combine(_directory, "settings.json");
        _draftPath = Path.Combine(_directory, "draft.txt");
    }

    public AppSettings Load()
    {
        try
        {
            AppSettings settings;
            lock (_ioSync)
            {
                if (!File.Exists(_settingsPath)) return new AppSettings();
                settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), _jsonOptions) ?? new AppSettings();
            }
            if (settings.SchemaVersion is >= 1 and < AppSettings.CurrentSchemaVersion)
            {
                // Version 1.0.0's local QA accidentally persisted Ctrl+Alt+7 on the
                // development machine. Some installations reached a later schema
                // before this repair existed, so schema 5 performs it once across
                // every previous settings version.
                if (string.Equals(settings.StartHotkey, "Ctrl+Alt+7", StringComparison.OrdinalIgnoreCase))
                {
                    settings.StartHotkey = HotkeyGesture.StartDefault.ToString();
                }
            }

            if (settings.SchemaVersion is 1 or 2)
            {
                settings.CorrectionPercent = settings.CorrectionLevel switch
                {
                    CorrectionLevel.Medium => 10,
                    CorrectionLevel.High => 25,
                    _ => 2
                };
                settings.CorrectionLevel = null;
            }

            if (settings.SchemaVersion is >= 1 and < AppSettings.CurrentSchemaVersion)
            {
                settings.SchemaVersion = AppSettings.CurrentSchemaVersion;
                Save(settings);
            }
            else if (settings.SchemaVersion != AppSettings.CurrentSchemaVersion)
            {
                return new AppSettings();
            }

            settings.WordsPerMinute = Math.Clamp(settings.WordsPerMinute, 10, 250);
            settings.CorrectionPercent = Math.Clamp(settings.CorrectionPercent, 0, 100);
            settings.WpmVariabilityPercent = Math.Clamp(settings.WpmVariabilityPercent, 0, 100);
            if (!Enum.IsDefined(settings.TimingMode)) settings.TimingMode = TimingMode.HumanLike;
            if (settings.Appearance is not ("Light" or "Dark" or "System")) settings.Appearance = "Light";
            settings.StartHotkey ??= HotkeyGesture.StartDefault.ToString();
            settings.ResumeHotkey ??= HotkeyGesture.ResumeDefault.ToString();
            settings.PauseHotkey ??= HotkeyGesture.PauseDefault.ToString();
            settings.StopHotkey ??= HotkeyGesture.StopDefault.ToString();
            return settings;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticLog.Write("Settings load failed", exception);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            lock (_ioSync)
            {
                if (cancellationToken.IsCancellationRequested) return;
                Directory.CreateDirectory(_directory);
                AtomicWrite(_settingsPath, JsonSerializer.Serialize(settings, _jsonOptions));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write("Settings save failed", exception);
        }
    }

    public string LoadDraft()
    {
        try
        {
            lock (_ioSync)
            {
                return File.Exists(_draftPath) ? File.ReadAllText(_draftPath) : string.Empty;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write("Draft load failed", exception);
            return string.Empty;
        }
    }

    public void SaveDraft(string draft, CancellationToken cancellationToken = default)
    {
        try
        {
            lock (_ioSync)
            {
                if (cancellationToken.IsCancellationRequested) return;
                Directory.CreateDirectory(_directory);
                AtomicWrite(_draftPath, draft);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write("Draft save failed", exception);
        }
    }

    public void DeleteDraft()
    {
        try
        {
            lock (_ioSync)
            {
                if (File.Exists(_draftPath)) File.Delete(_draftPath);
                File.Delete(Path.Combine(_directory, "position.json"));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write("Draft delete failed", exception);
        }
    }

    private static void AtomicWrite(string destination, string content)
    {
        var temporary = destination + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, destination, true);
    }

    internal static string GetDefaultDirectory()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable("SILENTTYPER_DATA_DIRECTORY");
        return string.IsNullOrWhiteSpace(overrideDirectory)
            ? GetPlatformDataDirectory()
            : overrideDirectory;
    }

    private static string GetPlatformDataDirectory()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library",
                "Application Support",
#if MACOS
                SilentTyper.Platform.MacOS.MacOSPermissionService.AppName);
#else
                "SilentTyper");
#endif
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SilentTyper");
    }
}
