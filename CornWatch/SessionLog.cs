using System.Text;

namespace CornWatch;

// Persistent per-day log at %AppData%\CornSystems\CornWatch\logs\yyyy-MM-dd.log.
// Every swallowed exception in the codebase reports here instead of vanishing
// into an empty catch {}. Repeats of one message are rate-limited (see Write).
internal static class SessionLog
{
    private const int RetentionDays = 14;
    // The same message is written at most once a minute; repeats in between are counted and the
    // count is written with the next copy. A fault that recurs every poll tick (even several,
    // interleaved) costs one line a minute each instead of one line per tick.
    private static readonly TimeSpan _repeatWindow = TimeSpan.FromMinutes(1);
    private const int MaxTracked = 512;

    private static readonly object _gate = new();
    private static readonly Dictionary<string, (DateTime lastWritten, int suppressed)> _recent = new(StringComparer.Ordinal);
    private static bool _pruned;

    public static void Write(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        try
        {
            var now = DateTime.Now;
            lock (_gate)
            {
                var suppressed = 0;
                if (_recent.TryGetValue(message, out var seen))
                {
                    if (now - seen.lastWritten < _repeatWindow)
                    {
                        _recent[message] = (seen.lastWritten, seen.suppressed + 1);
                        return;
                    }
                    suppressed = seen.suppressed;
                }
                if (_recent.Count >= MaxTracked) Forget(now);
                _recent[message] = (now, 0);

                AppPaths.EnsureDir(AppPaths.LogsDir);
                if (!_pruned) { Prune(); _pruned = true; }
                var text = $"[{now:HH:mm:ss}] {message}" +
                           (suppressed > 0 ? $" (repeated {suppressed} more times since the last entry)" : "") +
                           Environment.NewLine;
                File.AppendAllText(Path.Combine(AppPaths.LogsDir, $"{now:yyyy-MM-dd}.log"), text, Encoding.UTF8);
            }
        }
        catch { /* logging must never take the app down */ }
    }

    // Drops entries outside the repeat window so the table can't grow without bound.
    private static void Forget(DateTime now)
    {
        foreach (var key in _recent.Where(e => now - e.Value.lastWritten >= _repeatWindow).Select(e => e.Key).ToList())
            _recent.Remove(key);
        if (_recent.Count >= MaxTracked) _recent.Clear();
    }

    public static void Write(string tag, Exception ex) =>
        Write($"[{tag}] {ex.GetType().Name}: {ex.Message}");

    // Call once at startup to stamp each session in the log file.
    public static void SessionHeader() =>
        Write($"===== {AppInfo.Name} {AppInfo.Version} started — user={Environment.UserName}, " +
              $"elevated={AppInfo.IsElevated}, os={Environment.OSVersion.Version} =====");

    private static void Prune()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-RetentionDays);
            foreach (var f in Directory.GetFiles(AppPaths.LogsDir, "*.log").Where(p => File.GetLastWriteTime(p) < cutoff))
                File.Delete(f);
        }
        catch { /* prune is opportunistic */ }
    }
}
