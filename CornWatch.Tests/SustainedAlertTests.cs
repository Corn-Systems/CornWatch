using CornWatch.Core;
using CornWatch.Models;

namespace CornWatch.Tests;

public class SustainedAlertTests
{
    private static readonly DateTime _t0 = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static SystemSnapshot Busy(float cpu) => new()
    {
        CpuTotalUsage = cpu,
        RamTotalBytes = 100,
        RamUsedBytes = 30,
    };

    private static SystemSnapshot At(SustainTracker tracker, float cpu, double seconds)
    {
        var snap = Busy(cpu);
        HealthEvaluator.Evaluate(snap, new AppSettings(), tracker, _t0.AddSeconds(seconds));
        return snap;
    }

    [Fact]
    public void ASpikeShorterThanTheDelayRaisesNothing()
    {
        var tracker = new SustainTracker();
        Assert.Empty(At(tracker, 95f, 0).Alerts);
        Assert.Empty(At(tracker, 95f, 29).Alerts);
        Assert.Equal(100, At(tracker, 95f, 29.5).HealthScore);
    }

    [Fact]
    public void LoadHeldPastTheDelayRaisesTheAlert()
    {
        var tracker = new SustainTracker();
        At(tracker, 95f, 0);
        var snap = At(tracker, 95f, 30);
        Assert.Equal(AlertSeverity.Critical, Assert.Single(snap.Alerts).Severity);
    }

    [Fact]
    public void DroppingBelowTheLineRestartsTheTimer()
    {
        var tracker = new SustainTracker();
        At(tracker, 95f, 0);
        At(tracker, 10f, 20);
        Assert.Empty(At(tracker, 95f, 31).Alerts); // over again only since t=31
        Assert.Single(At(tracker, 95f, 61).Alerts);
    }

    [Fact]
    public void ZeroDelayAlertsAtOnce()
    {
        var snap = Busy(95f);
        HealthEvaluator.Evaluate(snap, new AppSettings { AlertSustainSeconds = 0 }, new SustainTracker(), _t0);
        Assert.Single(snap.Alerts);
    }

    [Fact]
    public void TemperaturesIgnoreTheDelay()
    {
        var snap = Busy(10f);
        snap.CpuTempAvailable = true;
        snap.CpuTemperature = 99f;
        HealthEvaluator.Evaluate(snap, new AppSettings(), new SustainTracker(), _t0);
        Assert.Equal("cpu.temp", Assert.Single(snap.Alerts).Id);
    }

    [Fact]
    public void FullVramIsAWarningNotACriticalBalloon()
    {
        var snap = Busy(10f);
        snap.Gpus = [new GpuInfo { Name = "GPU", VramUsagePercent = 99f, VramTotalMb = 8192, VramUsedMb = 8110 }];
        HealthEvaluator.Evaluate(snap, new AppSettings());
        var alert = Assert.Single(snap.Alerts);
        Assert.Equal(AlertSeverity.Warning, alert.Severity);
        Assert.Contains("nearly full", alert.Message);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(30, 30)]
    [InlineData(10_000, AppSettings.MaxAlertSustainSeconds)]
    public void DelayIsClamped(int input, int expected)
    {
        var settings = new AppSettings { AlertSustainSeconds = input };
        settings.Normalize();
        Assert.Equal(expected, settings.AlertSustainSeconds);
    }
}
