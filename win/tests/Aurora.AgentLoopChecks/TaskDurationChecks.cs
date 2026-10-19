using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class TaskDurationChecks
{
    internal static Task Run(string root, Action<bool, string> check)
    {
        foreach (var (ms, label) in new (long, string)[] { (0, "0秒"), (999, "0秒"), (59999, "59秒"),
            (60000, "1分00秒"), (303000, "5分03秒"), (3599999, "59分59秒"), (3600000, "1小时00分00秒"), (90061000, "25小时01分01秒") })
            check(new ChatMessage("Aurora", "结果", DurationMilliseconds: ms).DurationText == "耗时 " + label, "duration format " + label);
        var legacy = JsonSerializer.Deserialize<ChatMessage>("{\"Speaker\":\"Aurora\",\"Text\":\"旧结果\"}")!;
        check(!legacy.HasDuration && legacy.DurationText == "" && !JsonSerializer.Serialize(legacy).Contains("Duration"), "legacy records stay untimed without invented elapsed values");
        check(!new ChatMessage("你", "用户", DurationMilliseconds: 303000).HasDuration &&
            !new ChatMessage("Aurora", "结果", DurationMilliseconds: -1).HasDuration, "user messages and invalid durations remain hidden");
        var firstClock = new ManualTime(); var otherClock = new ManualTime(); var first = new RequestDuration(firstClock); var other = new RequestDuration(otherClock);
        firstClock.Advance(303000); otherClock.Advance(2000);
        check(first.ElapsedMilliseconds == 303000 && other.ElapsedMilliseconds == 2000, "concurrent request clocks are isolated and independent of wall clock");
        return Task.CompletedTask;
    }
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        internal void Advance(long milliseconds) => _ticks += milliseconds * TimeSpan.TicksPerMillisecond;
    }

}
