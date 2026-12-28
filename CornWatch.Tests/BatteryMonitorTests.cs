using CornWatch.Core;

namespace CornWatch.Tests;

public class BatteryMonitorTests
{
    [Theory]
    [InlineData(BatteryChargeStatus.High, false, true)]
    [InlineData(BatteryChargeStatus.NoSystemBattery, false, false)]
    [InlineData(BatteryChargeStatus.NoSystemBattery, true, false)]
    [InlineData(BatteryChargeStatus.Unknown, true, true)]   // Unknown has every flag set, NoSystemBattery too
    [InlineData(BatteryChargeStatus.Unknown, false, false)]
    public void UnknownStatusFallsBackToTheBatterysOwnData(BatteryChargeStatus status, bool hasData, bool expected) =>
        Assert.Equal(expected, BatteryMonitor.HasBattery(status, hasData));
}
