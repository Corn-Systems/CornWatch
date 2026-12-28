using CornWatch.Models;

namespace CornWatch.Core;

// Decides which critical alerts get a tray balloon: once each time an alert appears, and at most
// once per cooldown for the same alert, so a value hovering around its threshold can't nag.
// An alert that returns during the cooldown isn't dropped: it stays pending and is announced
// when the cooldown ends, if it is still critical. Used only on the poll thread.
internal sealed class AlertNotifier(TimeSpan cooldown)
{
    private readonly Dictionary<string, DateTime> _lastNotifiedUtc = [];
    private readonly HashSet<string> _announced = []; // critical now and already notified

    public List<HealthAlert> Due(IEnumerable<HealthAlert> alerts, DateTime nowUtc, bool enabled)
    {
        var critical = alerts.Where(a => a.Severity == AlertSeverity.Critical).ToList();
        _announced.IntersectWith(critical.Select(a => a.Id));
        if (!enabled) return [];

        var due = new List<HealthAlert>();
        foreach (var alert in critical)
        {
            if (_announced.Contains(alert.Id)) continue;
            if (_lastNotifiedUtc.TryGetValue(alert.Id, out var last) && nowUtc - last < cooldown) continue;
            _announced.Add(alert.Id);
            _lastNotifiedUtc[alert.Id] = nowUtc;
            due.Add(alert);
        }
        return due;
    }
}
