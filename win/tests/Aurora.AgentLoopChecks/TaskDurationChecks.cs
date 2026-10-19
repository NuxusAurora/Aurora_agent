using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class TaskDurationChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        foreach (var (ms, label) in new (long, string)[] { (0, "0秒"), (999, "0秒"), (59999, "59秒"),
            (60000, "1分00秒"), (303000, "5分03秒"), (3599999, "59分59秒"), (3600000, "1小时00分00秒"), (90061000, "25小时01分01秒") })
            check(new ChatMessage("Aurora", "结果", DurationMilliseconds: ms).DurationText == "耗时 " + label, "duration format " + label);
        var legacy = JsonSerializer.Deserialize<ChatMessage>("{\"Speaker\":\"Aurora\",\"Text\":\"旧结果\"}")!;
        check(!legacy.HasDuration && legacy.DurationText == "" && !JsonSerializer.Serialize(legacy).Contains("Duration"), "legacy records stay untimed without invented elapsed values");
        check(!new ChatMessage("你", "用户", DurationMilliseconds: 303000).HasDuration &&
            !new ChatMessage("Aurora", "结果", DurationMilliseconds: -1).HasDuration, "user messages and invalid durations remain hidden");
        var time = new ManualTime();
        var project = new ProjectConversationStore(Path.Combine(root, "duration-catalog"));
        var folder = project.AddProject(Path.Combine(root, "duration-project")); var chat = project.AddChat(folder.Id);
        using var session = new ConversationSession(chat, folder, project.SessionDirectory(chat.Id), new(0, 0, 1600, 1000),
            () => DesktopState.Initial, (_, _, _, _, _) => { time.Advance(123000); return Task.FromResult(new ExecutionReport([new("fixture", true, "SVG 已保存")])); }, time);
        session.Bind(new(new TimedPlanner(time, 180000, true)));
        await session.RunAsync("画 SVG", "用户");
        check(session.History.Last().DurationMilliseconds == 303000 && session.History.Last().Text == "✓ SVG 已保存", "Pro duration includes model and execution without altering reply text");
        check(new ChatHistoryStore(session.DataRoot).Load().Last().DurationText == "耗时 5分03秒", "elapsed milliseconds survive durable transcript reload");
        session.Bind(new(new TimedPlanner(time, 2000, false))); await session.RunAsync("第二次任务", "用户");
        check(session.History.Last().DurationMilliseconds == 2000 && !session.History[^2].HasDuration, "next task starts from zero and only its result has duration");
        session.Bind(new(new TimedPlanner(time, 7000, false, true))); await session.RunAsync("失败任务", "用户");
        check(session.History.Last().DurationMilliseconds == 7000 && session.History.Last().Text == "fixture failure", "failure records time consumed without claiming completion");
        var waiting = new SteeringPlanner(time); session.Bind(new(waiting));
        var running = session.RunAsync("原任务", "用户"); await waiting.Started.Task;
        time.Advance(60000); await session.RunAsync("补充要求", "用户"); await running;
        check(session.History.Last().DurationMilliseconds == 65000 && session.History.Last().Text == "调整完成", "steering keeps original start time across internal cancellation");
        var cancel = new SteeringPlanner(time); session.Bind(new(cancel));
        running = session.RunAsync("取消的任务", "用户"); await cancel.Started.Task; time.Advance(43000);
        await session.RunAsync("取消", "用户"); await running;
        check(session.History.Last().DurationMilliseconds == 43000 && session.History.Last().Text.Contains("已停止"), "explicit cancellation records consumed time on stopped result");
        var firstClock = new ManualTime(); var otherClock = new ManualTime(); var first = new RequestDuration(firstClock); var other = new RequestDuration(otherClock);
        firstClock.Advance(303000); otherClock.Advance(2000);
        check(first.ElapsedMilliseconds == 303000 && other.ElapsedMilliseconds == 2000, "concurrent request clocks are isolated and independent of wall clock");
    }
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        internal void Advance(long milliseconds) => _ticks += milliseconds * TimeSpan.TicksPerMillisecond;
    }
    private sealed class TimedPlanner(ManualTime time, long delay, bool actions, bool fail = false) : IPlanner
    {
        public Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { time.Advance(delay); if (fail) throw new IOException("fixture failure"); return Task.FromResult(new ActionPlan("结果", actions ? [new("fixture")] : [])); }
    }
    private sealed class SteeringPlanner(ManualTime time) : IPlanner
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            if (++_calls == 1) { Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancellation); }
            time.Advance(5000); return new("调整完成", []);
        }
    }
}
