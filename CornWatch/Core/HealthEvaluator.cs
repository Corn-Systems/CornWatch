using CornWatch.Models;

namespace CornWatch.Core;

// Turns a snapshot into a 0–100 health score plus alerts. Every check feeds both,
// so anything that costs score is also explained in the alert list.
internal static class HealthEvaluator
{
    internal const int DriveFailingPoints = 25, DriveWarningPoints = 10, DriveWornPoints = 5, BatteryLowPoints = 5;
    internal const float DriveWornPercent = 90f, BatteryLowPercent = 10f, BatteryWornPercent = 40f;

    // Integrated graphics get a small slice of system RAM as "dedicated" memory. It is nearly always
    // full and Windows spills into shared memory by design, so it isn't worth an alert.
    // Same value as VRAM_ALERT_MIN_MB in Dashboard.html.
    internal const float VramAlertMinMb = 1024f;

    // sustain = null (tests, one-off evaluations) judges every value at once. The monitor passes its
    // tracker, so usage checks (CPU, RAM, VRAM) need AlertSustainSeconds over the line before they count.
    public static void Evaluate(SystemSnapshot s, AppSettings c, SustainTracker? sustain = null, DateTime? nowUtc = null)
    {
        var score = 100;
        var alerts = new List<HealthAlert>();
        var hold = TimeSpan.FromSeconds(c.AlertSustainSeconds);
        var useSustain = sustain is not null && hold > TimeSpan.Zero;
        sustain?.BeginTick(nowUtc ?? DateTime.UtcNow);

        void Add(string id, string category, AlertSeverity severity, int points, string message)
        {
            score -= points;
            alerts.Add(new HealthAlert { Id = id, Category = category, Severity = severity, Message = message });
        }

        // usage: only counts once sustained. maxWarning: never raised as Critical (no tray balloon).
        void Check(string id, string category, float value, float warn, float crit,
            int warnPoints, int critPoints, string warnMessage, string critMessage,
            bool usage = false, bool maxWarning = false)
        {
            var overCrit = value > crit;
            var overWarn = value > warn;
            if (usage && useSustain)
            {
                // && short-circuits: a timer is only touched while its threshold is exceeded.
                overCrit = overCrit && sustain!.Sustained(id + ".crit", hold);
                overWarn = overWarn && sustain!.Sustained(id + ".warn", hold);
            }
            if (!overCrit && !overWarn) return;
            score -= overCrit ? critPoints : warnPoints;
            alerts.Add(new HealthAlert
            {
                Id = id,
                Category = category,
                Severity = overCrit && !maxWarning ? AlertSeverity.Critical : AlertSeverity.Warning,
                Message = overCrit ? critMessage : warnMessage,
            });
        }

        Check("cpu.usage", "CPU", s.CpuTotalUsage, c.CpuWarnPercent, c.CpuCritPercent, 10, 20,
            $"CPU at {s.CpuTotalUsage:0}%", $"CPU at {s.CpuTotalUsage:0}% — unusually high", usage: true);

        if (s.CpuTempAvailable)
            Check("cpu.temp", "CPU", s.CpuTemperature, c.CpuWarnTempC, c.CpuCritTempC, 10, 25,
                $"CPU temp {s.CpuTemperature:0}°C", $"CPU temp {s.CpuTemperature:0}°C — consider cooling");

        Check("ram.usage", "RAM", s.RamUsagePercent, c.RamWarnPercent, c.RamCritPercent, 10, 20,
            $"RAM at {s.RamUsagePercent:0}%", $"RAM at {s.RamUsagePercent:0}% — close some apps", usage: true);

        foreach (var d in s.Disks.Where(d => !d.IsRemovable))
            Check("disk." + d.DriveLetter, "Disk", d.UsagePercent, c.DiskWarnPercent, c.DiskCritPercent, 8, 15,
                $"{d.DriveLetter} is {d.UsagePercent:0}% full", $"{d.DriveLetter} is {d.UsagePercent:0}% full — almost out of space");

        foreach (var d in s.PhysicalDisks.Where(d => !d.IsRemovable))
        {
            if (d.Health == DriveHealth.Unhealthy) Add($"drive.{d.Name}.health", "Drive", AlertSeverity.Critical, DriveFailingPoints,
                $"{d.Name} is reported as failing — back up your files now");
            else if (d.Health == DriveHealth.Warning) Add($"drive.{d.Name}.health", "Drive", AlertSeverity.Warning, DriveWarningPoints,
                $"{d.Name} reports a health warning — back up soon");
            if (d.WearPercent is >= DriveWornPercent and var wear) Add($"drive.{d.Name}.wear", "Drive", AlertSeverity.Warning, DriveWornPoints,
                $"{d.Name} has used {wear:0}% of its rated life");
        }

        if (s.Battery is { } b)
        {
            if (!b.OnAcPower && b.ChargePercent <= BatteryLowPercent) Add("battery.low", "Battery", AlertSeverity.Warning, BatteryLowPoints,
                $"Battery at {b.ChargePercent:0}% — plug in soon");
            // Informational only: a worn battery is worth knowing about but isn't a system problem.
            if (b.WearPercent is >= BatteryWornPercent and var wear) Add("battery.wear", "Battery", AlertSeverity.Info, 0,
                $"Battery has lost {wear:0}% of its original capacity");
        }

        for (var i = 0; i < s.Gpus.Count; i++)
        {
            var g = s.Gpus[i];
            // Name the card only when there is more than one to tell apart.
            var who = s.Gpus.Count > 1 ? $"{g.Name}: " : string.Empty;
            if (g.TemperatureCelsius is { } temp)
                Check($"gpu{i}.temp", "GPU", temp, c.GpuWarnTempC, c.GpuCritTempC, 10, 25,
                    $"{who}GPU temp {temp:0}°C — running warm", $"{who}GPU temp {temp:0}°C — critical!");
            // Games fill VRAM by design, so a full card is worth a warning but never a critical balloon.
            if (g.VramTotalMb is > 0f and < VramAlertMinMb) continue;
            Check($"gpu{i}.vram", "GPU", g.VramUsagePercent, c.GpuVramWarnPercent, c.GpuVramCritPercent, 7, 15,
                $"{who}VRAM at {g.VramUsagePercent:0}%", $"{who}VRAM nearly full ({g.VramUsedMb:0}/{g.VramTotalMb:0} MB)",
                usage: true, maxWarning: true);
        }

        sustain?.EndTick();
        s.HealthScore = Math.Max(0, score);
        s.Alerts = alerts;
    }
}
