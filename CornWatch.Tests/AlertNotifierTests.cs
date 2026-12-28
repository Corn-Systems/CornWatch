using CornWatch.Core;
using CornWatch.Models;

namespace CornWatch.Tests;

public class AlertNotifierTests
{
    private static readonly DateTime _t0 = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private static readonly HealthAlert[] _hot = [new() { Id = "cpu.temp", Severity = AlertSeverity.Critical }];
    private static readonly HealthAlert[] _none = [];

    private readonly AlertNotifier _notifier = new(TimeSpan.FromMinutes(5));

    private int At(double minutes, HealthAlert[] alerts, bool enabled = true) =>
        _notifier.Due(alerts, _t0.AddMinutes(minutes), enabled).Count;

    [Fact]
    public void AnAlertIsAnnouncedOnceWhileItLasts()
    {
        Assert.Equal(1, At(0, _hot));
        Assert.Equal(0, At(1, _hot));
        Assert.Equal(0, At(60, _hot));
    }

    [Fact]
    public void AnAlertThatReturnsDuringTheCooldownIsAnnouncedWhenItEnds()
    {
        Assert.Equal(1, At(0, _hot));
        Assert.Equal(0, At(1, _none));
        Assert.Equal(0, At(3, _hot));
        Assert.Equal(0, At(4.9, _hot));
        Assert.Equal(1, At(5, _hot));
        Assert.Equal(0, At(30, _hot));
    }

    [Fact]
    public void AnAlertThatClearsBeforeTheCooldownEndsStaysQuiet()
    {
        Assert.Equal(1, At(0, _hot));
        Assert.Equal(0, At(1, _none));
        Assert.Equal(0, At(3, _hot));
        Assert.Equal(0, At(4, _none));
        Assert.Equal(0, At(6, _none));
    }

    [Fact]
    public void WarningsAreNeverAnnounced() =>
        Assert.Equal(0, At(0, [new() { Id = "cpu.temp", Severity = AlertSeverity.Warning }]));

    [Fact]
    public void TurningNotificationsOnAnnouncesWhatIsStillCritical()
    {
        Assert.Equal(0, At(0, _hot, enabled: false));
        Assert.Equal(1, At(1, _hot));
    }
}
