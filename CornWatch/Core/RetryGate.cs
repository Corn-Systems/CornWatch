namespace CornWatch.Core;

// Spaces out retries of a data source that failed: every 30 s at first, then every 5 minutes, so a
// one-off error recovers by itself and a source this PC doesn't have costs next to nothing.
// Times are Environment.TickCount64 milliseconds. Used only on the poll thread.
internal sealed class RetryGate
{
    internal const long ShortDelayMs = 30_000, LongDelayMs = 300_000;
    internal const int ShortRetries = 3;

    private long _retryAt = long.MinValue;

    public int Failures { get; private set; }

    public bool IsOpen(long nowMs) => nowMs >= _retryAt;

    public void Succeeded()
    {
        Failures = 0;
        _retryAt = long.MinValue;
    }

    public void Failed(long nowMs)
    {
        Failures++;
        _retryAt = nowMs + (Failures <= ShortRetries ? ShortDelayMs : LongDelayMs);
    }
}
