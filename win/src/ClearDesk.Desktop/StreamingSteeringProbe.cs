using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Isolated fixture only: no model, real account, tool, desktop mutation or client replacement.
internal static class StreamingSteeringProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        MainWindow? main = null;
        WidgetHost? host = null;
        void Check(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
        async Task Capture(string name)
        {
            await main!.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        async Task Wait(Func<bool> ready)
        {
            for (var count = 0; !ready() && count < 200; count++) await Task.Delay(10);
            if (!ready()) throw new TimeoutException("Probe phase did not arrive");
        }
        try
        {
            var screen = new ScreenArea(0, 0, 1280, 800);
            host = new(new TestMusicViewSource(), new DesktopLayer());
            var planner = new Planner();
            var data = Path.Combine(output, "data");
            main = new(new DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new External()), host, planner, screen, "", history: new(data));
            Application.Current.MainWindow = main;
            main.Show();
            var run = main.RunRequestAsync("整理桌面");
            await Wait(() => planner.Requests.Count == 1);
            Check(main.CurrentActivity == "正在读取文件…" && main.FullFeedback == main.CurrentActivity, "compact view shows only current activity while input stays enabled");
            Check(main.Request.IsEnabled && !main.Request.IsReadOnly, "input remains editable during execution");
            await Capture("current-action");
            foreach (var activity in new[] { "正在等待模型处理工具结果…", "模型正在思考…", "模型正在生成回复…",
                "正在检查模型结果…", "正在写入文件…", "正在等待命令结果…" })
            {
                planner.Progress!(activity);
                Check(main.CurrentActivity == activity && main.FullFeedback == activity &&
                    main.ChatHistory.Count(message => message.Speaker == "Aurora") == 1,
                    "current model/tool stage replaces the same visible status: " + activity);
            }
            await Capture("waiting-command");
            planner.Progress!("正在查找文件…"); planner.Progress!("正在读取文件…");
            Check(main.ChatHistory.Count(message => message.Speaker == "Aurora") == 1, "activity replaces one transient transcript row");
            main.Request.Text = "先别整理，改成只添加时钟";
            await main.RunRequestAsync(main.Request.Text);
            await main.RunRequestAsync("时钟放左上角");
            await Wait(() => planner.Cleaning);
            Check(planner.Requests.Count == 1, "new direction waits for cancelled request cleanup");
            Check(main.CurrentActivity == "正在按新要求调整方向…", "steering immediately replaces old progress");
            planner.Cleanup.TrySetResult();
            await Wait(() => planner.Requests.Count == 2);
            Check(planner.Steering.Single() == "先别整理，改成只添加时钟\n时钟放左上角" && planner.MaxActive == 1, "rapid corrections retain order and never overlap planner executions");
            Check(main.ChatHistory.Count(message => message.Speaker == "你" && message.Text == "时钟放左上角") == 1, "each interruption appears once in user history");
            planner.OldProgress!("迟到的旧进度");
            await Task.Delay(30);
            Check(main.CurrentActivity == "正在读取文件…", "late callback from cancelled request cannot replace current activity");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(350);
            await Capture("expanded-action");
            Check(main.HistoryExpanded && main.Request.IsEnabled, "expanded history retains activity and editable input");
            Check(!File.ReadAllText(Path.Combine(data, "chat-history.json")).Contains("正在读取文件"), "transient progress is excluded from persisted chat");
            planner.Finish.TrySetResult();
            await run;
            Check(!main.IsBusy && main.CurrentActivity.Length == 0 && main.ChatHistory.All(message => message.Text != "正在读取文件…"), "terminal reply removes activity and request resources");

            planner.Reset();
            var cancelling = main.RunRequestAsync("再次整理");
            await Wait(() => planner.Active == 1);
            await main.RunRequestAsync("换方向");
            await main.RunRequestAsync("取消");
            planner.Cleanup.TrySetResult();
            await cancelling;
            Check(planner.Requests.Count == 3 && !main.IsBusy, "explicit cancellation clears queued steering instead of restarting it");

            planner.Reset();
            var closing = main.RunRequestAsync("关闭期间任务");
            await Wait(() => planner.Active == 1);
            await main.RunRequestAsync("关闭前插话");
            main.Close();
            planner.Cleanup.TrySetResult();
            await closing;
            Check(planner.Requests.Count == 4 && !main.IsBusy && !main.IsThinking && main.CurrentActivity.Length == 0 && !main.IsVisible,
                "closing clears pending directions, activity and animation resources");
            planner.OldProgress!("关闭后的迟到进度");
            Check(main.CurrentActivity.Length == 0, "closed window rejects delayed progress");
            File.WriteAllText(Path.Combine(output, "streaming-steering.json"), JsonSerializer.Serialize(new { passed = true, count = checks.Count, checks }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
        finally { host?.Dispose(); }
    }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("Probe cannot execute external actions");
    }
    private sealed class Planner : IPlanner
    {
        public readonly List<string> Requests = [], Steering = [];
        public int Active, MaxActive;
        public bool Cleaning;
        public TaskCompletionSource Cleanup = new(TaskCreationOptions.RunContinuationsAsynchronously), Finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Action<string>? Progress, OldProgress;
        public void Reset() { Cleaning = false; Cleanup = new(TaskCreationOptions.RunContinuationsAsynchronously); Finish = new(TaskCreationOptions.RunContinuationsAsynchronously); }
        public bool SteerTask(string adjustment)
        {
            if (Active != 0) throw new InvalidOperationException("Old planner still active");
            Steering.Add(adjustment); return true;
        }
        public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => PlanAsync(request, state, screen, cancellation, null);
        public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation, Action<string>? progress)
        {
            Requests.Add(request); Active++; MaxActive = Math.Max(MaxActive, Active); Progress = progress;
            try
            {
                progress?.Invoke("正在读取文件…");
                await Finish.Task.WaitAsync(cancellation);
                return new("完成", []);
            }
            catch (OperationCanceledException)
            {
                OldProgress = progress; Cleaning = true;
                await Cleanup.Task;
                throw;
            }
            finally { Active--; }
        }
    }
}
