using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Services;

/// <summary>Writes to SQLite logs table and notifies live views; never throws into audio paths.</summary>
public sealed class LogService
{
    private readonly IPresetStore _store;

    public LogService(IPresetStore store) => _store = store;

    public event EventHandler<LogEntry>? Logged;

    public void Write(string level, string source, string message)
    {
        var entry = new LogEntry
        {
            Timestamp = DateTime.UtcNow,
            Level = level,
            Source = source,
            Message = message
        };
        Logged?.Invoke(this, entry);
        _ = Task.Run(async () =>
        {
            try { await _store.AddLogAsync(entry).ConfigureAwait(false); }
            catch { /* logging must never crash the app */ }
        });
    }

    public void Info(string source, string message) => Write("INFO", source, message);
    public void Warn(string source, string message) => Write("WARN", source, message);
    public void Error(string source, string message) => Write("ERROR", source, message);
    public Task<List<LogEntry>> RecentAsync(int count = 100) => _store.GetRecentLogsAsync(count);
}
