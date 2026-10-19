namespace ClearDesk.Desktop;

// Request-owned monotonic time; steering keeps the same clock, new tasks get a new one.
internal sealed class RequestDuration(TimeProvider time)
{
    private readonly long _started = time.GetTimestamp();
    internal long ElapsedMilliseconds => Math.Max(0, (long)time.GetElapsedTime(_started).TotalMilliseconds);
}
