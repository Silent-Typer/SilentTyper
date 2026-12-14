using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SilentTyper.Core;

namespace SilentTyper.App.Services;

public sealed record TypingProfile(string Name, TypingOptions Options, int IntervalMs, decimal DelaySeconds,
    bool UseCustomStartDelay = false, bool Favorite = false)
{
    public override string ToString() => Favorite ? "★ " + Name : Name;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Description => (Options.ExactIntervalMs is int ms ? $"{ms} ms per key" : $"{Options.WordsPerMinute} wpm") +
        $"  ·  {DelaySeconds:0.###} s delay";
}

internal sealed record RecoveryPoint(string Fingerprint, int Completed, string? Original = null)
{
    public static string Identify(string draft) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(draft)));
}

public sealed partial class SettingsService
{
    private long _progressRevision;

    internal void SaveProgress(RecoveryPoint? point, bool immediately)
    {
        // An older worker must never recreate a cleared checkpoint or rewind a newer one.
        var revision = Interlocked.Increment(ref _progressRevision);
        void Commit()
        {
            lock (_ioSync)
            {
                if (revision == Volatile.Read(ref _progressRevision))
                    WriteLocal("recovery.json", point);
            }
        }
        if (immediately || point is null) Commit();
        else _ = Task.Run(Commit);
    }

    internal T? ReadLocal<T>(string file) where T : class
    {
        try
        {
            lock (_ioSync)
            {
                var path = Path.Combine(_directory, file);
                return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), _jsonOptions) : null;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write($"Could not read {file}", error);
            return null;
        }
    }

    internal bool WriteLocal<T>(string file, T? data) where T : class
    {
        try
        {
            lock (_ioSync)
            {
                var path = Path.Combine(_directory, file);
                if (data is null) File.Delete(path);
                else
                {
                    Directory.CreateDirectory(_directory);
                    AtomicWrite(path, JsonSerializer.Serialize(data, _jsonOptions));
                }
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write($"Could not update {file}", error);
            return false;
        }
    }
}
