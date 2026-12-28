using CornWatch.Core;

namespace CornWatch.Tests;

public class RetryGateTests
{
    [Fact]
    public void OneFailureIsRetriedAfterTheShortDelay()
    {
        var gate = new RetryGate();
        Assert.True(gate.IsOpen(0));
        gate.Failed(0);
        Assert.False(gate.IsOpen(RetryGate.ShortDelayMs - 1));
        Assert.True(gate.IsOpen(RetryGate.ShortDelayMs));
    }

    [Fact]
    public void RepeatedFailuresBackOffAndSuccessResets()
    {
        var gate = new RetryGate();
        for (var i = 0; i <= RetryGate.ShortRetries; i++) gate.Failed(0);
        Assert.False(gate.IsOpen(RetryGate.ShortDelayMs));
        Assert.True(gate.IsOpen(RetryGate.LongDelayMs));

        gate.Succeeded();
        Assert.Equal(0, gate.Failures);
        Assert.True(gate.IsOpen(0));
    }
}
