namespace CornWatch.Core;

// Remembers since when each usage check has been over its threshold, so a one-second spike
// (a game loading, a compile starting) doesn't raise an alert. Used only on the poll thread.
internal sealed class SustainTracker
{
    private readonly Dictionary<string, DateTime> _since = [];
    private readonly HashSet<string> _seen = [];
    private DateTime _now = DateTime.UtcNow;

    // Call at the start of each evaluation.
    public void BeginTick(DateTime nowUtc)
    {
        _now = nowUtc;
        _seen.Clear();
    }

    // Call only while the value is over the threshold named by key. True once it has stayed
    // over for at least `needed` without a break.
    public bool Sustained(string key, TimeSpan needed)
    {
        _seen.Add(key);
        if (!_since.TryGetValue(key, out var since)) _since[key] = since = _now;
        return _now - since >= needed;
    }

    // Call at the end of each evaluation: a threshold not reported this tick has dropped back,
    // so its timer starts again next time.
    public void EndTick()
    {
        foreach (var key in _since.Keys.Where(k => !_seen.Contains(k)).ToList()) _since.Remove(key);
    }
}
