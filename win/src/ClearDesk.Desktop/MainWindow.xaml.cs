using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class MainWindow : Window
{
    private readonly DesktopController _controller;
    private readonly DesktopOperationCoordinator _desktopOperations;
    internal DesktopOperationCoordinator DesktopOperations => _desktopOperations;
    private readonly WidgetHost _host;
    private IPlanner _planner;
    private readonly ScreenArea _screen;
    private CancellationTokenSource? _request;
    private bool _closeAfterRequest;
    private int _markGeneration;
    private TaskCompletionSource? _markSettled;
    private ClockGroup? _markClock;
    private IEnumerable<ScaleTransform> MarkScales => [TopFootScale, RightFootScale, LeftFootScale, UpperRightRayScale, BottomRayScale, UpperLeftRayScale, CenterScale];
    internal bool IsBusy => _request is not null || (_projectHub?.Active.IsBusy ?? false) || _recoveryOpen;
    internal bool IsThinking { get; private set; }
    internal void ShowExternalError(string text) { ShowFeedback(text); RecordChat("Aurora", text); }
    public MainWindow(DesktopController controller, WidgetHost host, IPlanner planner, ScreenArea screen, string warning, AgentVariantPreferences? variants = null, ChatHistoryStore? history = null)
    {
        InitializeComponent(); _controller = controller; _host = host; _planner = planner; _screen = screen;
        _desktopOperations = new(controller);
        SourceInitialized += (_, _) => NativeWindowTheme.Apply(this);
        // Allocate the native surface once. The visible panel grows inside it.
        Height = Math.Max(44, Math.Min(440, screen.Height - 48));
        Left = screen.X + Math.Max(0, screen.Width - Width - 24);
        Top = screen.Y + Math.Max(0, screen.Height - Height - 24);
        if (warning != "") ShowFeedback(warning);
        InitializeChatHistory(history);
        InitializeAgentVariant(variants);
        if (warning != "") RecordChat("Aurora", warning);
        InitializeMessageExpansion();
        InitializeTypingMotion();
        InitializeIdleHints();
        InitializeUpdateAvailability();
        ShowConversationWarning();
        Loaded += (_, _) => Request.Focus();
        Closed += (_, _) => { CloseMessageExpansion(); ResetMark(); };
        Closing += (_, args) =>
        {
            if (BeginControlApiClose(args)) return;
            if (_projectHub is not null)
            {
                if (_projectHub.AnyBusy && !_closingProjectSessions) { args.Cancel = true; _ = CloseProjectSessionsAsync(); return; }
                try { _projectHub.Active.Draft = Request.Text; _projectHub.Active.SaveDraft(); _projectHub.DiscardEmpty(); }
                catch (Exception error) { args.Cancel = true; ShowExternalError(error.Message); return; }
            }
            if (_recoveryWindow is not null) { args.Cancel = true; _closeAfterRecovery = true; _recoveryWindow.Close(); return; }
            if (_request is null) return;
            args.Cancel = true; _closeAfterRequest = true; _request.Cancel();
        };
    }
    private async void Request_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // IME composition uses ImeProcessed; it must not submit unfinished Chinese text.
        if (e.Key != Key.Enter) return;
        if (HasProSizing && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        e.Handled = true;
        await RunRequestAsync(Request.Text);
    }
    public async Task<(ActionPlan? Plan, ExecutionReport? Report)> RunRequestAsync(string text)
        => await RunRequestAsync(text, true);
    private async Task<(ActionPlan? Plan, ExecutionReport? Report)> RunRequestAsync(string text, bool recordUser)
    {
        if (_projectHub is not null) return await RunProjectRequestAsync(text);
        RecordIdleHintActivity();
        CompleteStartupMotion(false);
        DismissStartupWelcome();
        text = text.Trim();
        var externalRequest = text.StartsWith(GatewayPlanner.ExternalRequestPrefix, StringComparison.Ordinal);
        void ClearInput() { if (!externalRequest) Request.Clear(); }
        if (text.Length == 0) return (null, null);
        if (_recoveryOpen) { ShowExternalError("请先关闭恢复窗口，再执行新的操作。"); return (null, null); }
        if (text is "恢复全部" or "恢复所有修改" or "恢复Aurora的修改" or "恢复 Aurora 的修改") { Request.Clear(); OpenRecovery(); return (null, null); }
        if (recordUser) RecordChat(externalRequest ? "外部 API" : "你", text);
        if (_request is not null)
        {
            if (text is "任务状态" or "查看任务") { Request.Clear(); ShowFeedback(_planner.TaskStatus); }
            else if (text is "暂停" or "暂停任务") { _queuedSteering.Clear(); Request.Clear(); try { _planner.PauseTask(); } catch (Exception error) { ShowExternalError(error.Message); } finally { _request.Cancel(); } Status.Text = "正在暂停…"; }
            else if (text is "取消" or "停止" or "算了" or "取消任务") { _queuedSteering.Clear(); Request.Clear(); try { _planner.CancelTask(); } catch (Exception error) { ShowExternalError(error.Message); } finally { _request.Cancel(); } Status.Text = "正在停止…"; }
            else { ClearInput();
                if (_newWorkTask || text.StartsWith("新任务：", StringComparison.Ordinal)) { _queuedSteering.Clear(); _queuedSteering.Add(text.StartsWith("新任务：", StringComparison.Ordinal) ? text : "新任务：" + text); _newWorkTask = false; }
                else _queuedSteering.Add(text);
                _request.Cancel(); ShowActivity("正在按新要求调整方向…"); }
            return (null, null);
        }
        ClearInput();
        if (text is "新对话" or "开始新对话") _newWorkTask = true;
        if (recordUser && !IsTaskCommand(text) && !text.StartsWith("补充任务：", StringComparison.Ordinal))
        {
            if (text.StartsWith("新任务：", StringComparison.Ordinal)) text = text["新任务：".Length..].Trim();
            else if (_newWorkTask) _newWorkTask = false;
            else if (_planner is GatewayPlanner { CanSteerWork: true }) text = "补充任务：" + text;
        }
        ClearFeedback();
        using var request = new CancellationTokenSource();
        var quitting = false;
        var acceptingProgress = true;
        _request = request;
        Status.Text = "正在理解…";
        Result.Text = text;
        try
        {
            StartThinking();
            ShowActivity("正在理解你的要求…");
            var snapshot = _controller.Snapshot;
            var plan = await _planner.PlanAsync(text, snapshot, _screen, request.Token, activity =>
            {
                void Update() { if (acceptingProgress && ReferenceEquals(_request, request) && !request.IsCancellationRequested && !_closeAfterRequest) ShowActivity(activity); }
                if (Dispatcher.CheckAccess()) Update(); else Dispatcher.BeginInvoke(new Action(Update));
            });
            acceptingProgress = false;
            request.Token.ThrowIfCancellationRequested();
            quitting = plan.Actions is [{ Kind: "quit" }];
            if (plan.Actions.Length == 0) { var reply = WithToolResults(plan.Reply); ShowFeedback(reply); RecordChat("Aurora", reply); _planner.ReportExecution(text, true, string.IsNullOrWhiteSpace(reply) ? "工具轮正常结束，没有本地动作。" : reply); Status.Text = _planner is GatewayPlanner { CanSteerWork: true } ? "等你补充" : "好了"; return (plan, null); }
            Status.Text = "正在调整…";
            ShowActivity("正在调整桌面…");
            _planner.PrepareExecution(text);
            var report = await _desktopOperations.ExecuteAsync(plan, snapshot.Revision, request.Token, text, kind =>
            { if (!request.IsCancellationRequested && !_closeAfterRequest) ShowActivity(DesktopActivity(kind)); });
            _planner.ReportExecution(text, report.Success, WithToolResults(report.Message));
            Result.Text = report.Success && plan.Actions.Any(action => action.Kind == "apply_template") ?
                string.Join(" ", report.Results.Where(result => result.Kind is "apply_template" or "configure_dock" or "save_template").Select(result => result.Message)) :
                report.Success && report.Results.Length > 3 ? "已按你的要求调整桌面。" :
                report.Success ? string.Join(" ", report.Results.Select(x => x.Message)) :
                string.Join(" ", report.Results.Where(x => !x.Success).Select(x => x.Message));
            Status.Text = report.Success ? "好了" : "有操作未完成";
            RecordChat("Aurora", WithToolResults(string.Join(Environment.NewLine, report.Results.Select(result => result.Success ? result.Message : "未完成：" + result.Message))));
            if (!report.Success) ShowFeedback(Result.Text);
            else ClearFeedback();
            return (plan, report);
        }
        catch (OperationCanceledException) { Status.Text = "已停止"; Result.Text = WithToolResults("已停止剩余操作。已完成的组件调整可以说「撤销」。"); _planner.RecordOutcome(text, Result.Text); if (_queuedSteering.Count == 0 && !_newWorkTask && !_newTaskConversationResetPending) { ClearFeedback(); RecordChat("Aurora", Result.Text); } }
        catch (Exception error) { Status.Text = "暂未完成"; var outcome = WithToolResults(error.Message); _planner.RecordOutcome(text, "执行未完成：" + outcome); ShowExternalError(outcome); }
        finally
        {
            acceptingProgress = false;
            IsThinking = false;
            try { if (!_closeAfterRequest && !_exitToLightAfterRequest && !quitting) await SettleMarkAsync(); }
            finally
            {
                ResetMark(); _request = null; RefreshProSend(); EndActivity(); QueueMessageRefresh();
                if (_exitToLightAfterRequest)
                {
                    var animateExit = _exitToLightAnimate;
                    _exitToLightAfterRequest = false;
                    _exitToLightAnimate = false;
                    _queuedSteering.Clear();
                    ExitProToLight(animateExit);
                }
                if (_newTaskConversationResetPending)
                {
                    _newTaskConversationResetPending = false;
                    try { _planner.BeginTask(); CompleteNewTaskPresentation(); }
                    catch (Exception error) { ShowExternalError(error.Message); }
                }
                if (_closeAfterRequest) { _queuedSteering.Clear(); Close(); }
                else if (_queuedSteering.Count > 0 && !quitting)
                {
                    var adjustment = string.Join("\n", _queuedSteering); _queuedSteering.Clear();
                    try
                    {
                        if (adjustment.StartsWith("新任务：", StringComparison.Ordinal)) await RunRequestAsync(adjustment["新任务：".Length..], false);
                        else { _planner.SteerTask(adjustment); await RunRequestAsync(adjustment, false); }
                    }
                    catch (Exception error) { ShowExternalError(error.Message); }
                }
                else { ShowConversationWarning(); QueueMessageRefresh(); _ = RefreshTokenReminderAsync(); }
            }
        }
        return (null, null);
    }
    private string WithToolResults(string message) => string.Join(Environment.NewLine, new[] { _planner.ToolExecutionSummary, message }.Where(value => !string.IsNullOrWhiteSpace(value)));
    private void StartThinking()
    {
        // Transfer the displayed pose before releasing the input timer. Both
        // transforms are updated in one dispatcher turn, with no upright frame.
        var typingAngle = TypingRotation.Angle;
        var typingSpeed = _typingSpeed;
        StopTypingMotion();
        StopMessageMotion();
        RefreshAgentVariant();
        IsThinking = true; var generation = ++_markGeneration;
        if (!SystemParameters.ClientAreaAnimation) { AgentMark.Opacity = 0.55; return; }
        // Ease into the cycle's slowest speed (75 degrees/second).
        var from = ThinkingRotation.Angle + typingAngle;
        var boost = typingSpeed > 0 ? new SubmissionSpinEase(typingSpeed) : null;
        var travel = boost?.Travel ?? 6.75;
        var entry = new DoubleAnimation(from, from + travel, TimeSpan.FromSeconds(boost is null ? .18 : .9))
        { EasingFunction = boost is null ? new QuadraticEase { EasingMode = EasingMode.EaseIn } : boost };
        entry.Completed += (_, _) =>
        {
            if (!IsThinking || generation != _markGeneration) return;
            var duration = TimeSpan.FromSeconds(2.4);
            var cycle = new ParallelTimeline { Duration = duration, RepeatBehavior = RepeatBehavior.Forever };
            cycle.Children.Add(new DoubleAnimation(from + travel, from + travel + 360, duration) { EasingFunction = new ThinkingPaceEase { EasingMode = EasingMode.EaseIn } });
            var breath = new DoubleAnimationUsingKeyFrames { Duration = duration };
            breath.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            breath.KeyFrames.Add(new EasingDoubleKeyFrame(0.72, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.2))) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            breath.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(duration)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            cycle.Children.Add(breath);
            ApplyMarkClock(cycle);
        };
        Timeline.SetDesiredFrameRate(entry, 60);
        ThinkingRotation.Angle = from;
        ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty, entry);
    }
    private sealed class SubmissionSpinEase : EasingFunctionBase
    {
        private readonly double _initial;
        private const double Peak = 660, Normal = 75, Rise = .12, Fall = .78;
        internal double Travel => (_initial + Peak) * Rise / 2 + (Peak + Normal) * Fall / 2;
        internal SubmissionSpinEase(double initial) { _initial = initial; EasingMode = EasingMode.EaseIn; }
        // Integrate a cosine velocity ramp: preserve entry velocity, accelerate,
        // then brake gently to the existing cycle's 75 degrees/second boundary.
        private static double Integral(double from, double to, double time, double duration)
            => (from + to) * time / 2 + (from - to) * duration * Math.Sin(Math.PI * time / duration) / (2 * Math.PI);
        protected override double EaseInCore(double progress)
        {
            var time = progress * (Rise + Fall);
            var distance = time <= Rise ? Integral(_initial, Peak, time, Rise)
                : (_initial + Peak) * Rise / 2 + Integral(Peak, Normal, time - Rise, Fall);
            return distance / Travel;
        }
        protected override Freezable CreateInstanceCore() => new SubmissionSpinEase(_initial);
    }
    private Task SettleMarkAsync()
    {
        ++_markGeneration;
        if (!SystemParameters.ClientAreaAnimation || !ThinkingRotation.HasAnimatedProperties) return Task.CompletedTask;
        var from = ThinkingRotation.Angle;
        // Keep moving forwards to the next equivalent pose; the nearest pose can reverse.
        var target = Math.Ceiling(from / MarkRestingInterval) * MarkRestingInterval;
        var size = CenterScale.ScaleX;
        if (Math.Abs(target - from) < 0.1 && Math.Abs(size - 1) < 0.001) return Task.CompletedTask;
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _markSettled = settled;
        var duration = TimeSpan.FromMilliseconds(240);
        var exit = new ParallelTimeline { Duration = duration };
        exit.Children.Add(new DoubleAnimation(from, target, duration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        exit.Children.Add(new DoubleAnimation(size, 1, duration) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        exit.Completed += (_, _) => settled.TrySetResult();
        ApplyMarkClock(exit);
        return settled.Task;
    }
    private void ResetMark()
    {
        ++_markGeneration;
        _markSettled?.TrySetResult(); _markSettled = null;
        _markClock?.Controller?.Remove(); _markClock = null;
        ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        foreach (var scale in MarkScales)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = scale.ScaleY = 1;
        }
        ThinkingRotation.Angle = 0; AgentMark.Opacity = 1;
    }
    private void ApplyMarkClock(ParallelTimeline motion)
    {
        Timeline.SetDesiredFrameRate(motion, 60);
        var previous = _markClock;
        _markClock = (ClockGroup)motion.CreateClock(true);
        ThinkingRotation.ApplyAnimationClock(RotateTransform.AngleProperty, (AnimationClock)_markClock.Children[0]);
        var breath = (AnimationClock)_markClock.Children[1];
        foreach (var scale in MarkScales)
        {
            scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, breath);
            scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, breath);
        }
        _markClock.Controller?.Begin();
        previous?.Controller?.Remove();
    }
    private sealed class ThinkingPaceEase : EasingFunctionBase
    {
        // Integrate a periodic speed curve: 75 -> 225 -> 75 degrees/second,
        // with continuous velocity across the repeat boundary.
        protected override double EaseInCore(double progress) => progress - Math.Sin(2 * Math.PI * progress) / (4 * Math.PI);
        protected override Freezable CreateInstanceCore() => new ThinkingPaceEase();
    }
    private void ShowFeedback(string text)
    {
        Result.Text = text;
        SetFeedback(text);
    }

    public async Task RunSmokeAsync(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            const string first = "让歌词变成两份，在边上加一只小猫，打开bilibili";
            Request.Text = first;
            var firstRun = await RunRequestAsync(Request.Text);
            var plan = firstRun.Plan ?? throw new InvalidOperationException(Result.Text);
            var report = firstRun.Report ?? throw new InvalidOperationException(Result.Text);
            if (!report.Success) throw new InvalidOperationException(report.Message);
            var state = _controller.Snapshot;
            if (state.Widgets.Count(x => x.Kind == "lyrics") != 2 || state.Widgets.Count(x => x.Kind == "cat") != 1 || !plan.Actions.Any(x => x.Kind == "open_website"))
                throw new InvalidOperationException("真实 AI 未正确理解复合指令。");
            Result.Text = "已放好两份歌词和一只小猫，并发送 Bilibili 打开请求。"; Status.Text = "好了";
            await Dispatcher.InvokeAsync(() => { UpdateLayout(); foreach (var window in _host.Windows) window.UpdateLayout(); }, System.Windows.Threading.DispatcherPriority.Render);
            VerifyConversationOnly(this);
            Capture(this, Path.Combine(output, "main.png"));
            foreach (var window in _host.Windows)
            {
                NativeProbe.Verify(window); VerifyConversationOnly(window);
                Capture(window, Path.Combine(output, window.Model.Id + ".png"));
            }
            const string adjustment = "只把第二份歌词放大到28号，再把小猫放在第一份歌词下方";
            var fineRun = await RunRequestAsync(adjustment);
            var follow = fineRun.Plan ?? throw new InvalidOperationException(Result.Text);
            var adjusted = fineRun.Report ?? throw new InvalidOperationException(Result.Text);
            var changed = _controller.Snapshot;
            if (!adjusted.Success || changed.Widgets.Single(x => x.Id == "lyrics-2").FontSize != 28 || changed.Widgets.Single(x => x.Id == "lyrics-1").FontSize != state.Widgets.Single(x => x.Id == "lyrics-1").FontSize || changed.Widgets.Single(x => x.Id == "cat-1").Y != Math.Min(_screen.Y + _screen.Height - 188, changed.Widgets.Single(x => x.Id == "lyrics-1").Y + 210))
                throw new InvalidOperationException("真实 AI 细调、相邻定位或实例隔离失败。");
            var undoRun = await RunRequestAsync("撤销刚才的修改");
            var undo = undoRun.Plan ?? throw new InvalidOperationException(Result.Text);
            var restored = undoRun.Report ?? throw new InvalidOperationException(Result.Text);
            if (!restored.Success || undo.Actions is not [{ Kind: "undo" }] || !_controller.Snapshot.Widgets.SequenceEqual(state.Widgets)) throw new InvalidOperationException("对话撤销失败。");
            var pending = RunRequestAsync("再加一份歌词");
            await Task.Delay(250);
            await RunRequestAsync("取消");
            await pending;
            if (Status.Text != "已停止" || !_controller.Snapshot.Widgets.SequenceEqual(state.Widgets)) throw new InvalidOperationException("对话取消没有生效。");
            if (Directory.EnumerateDirectories(Path.Combine(output, "data", "ai-jobs")).Any()) throw new InvalidOperationException("取消后 AI 临时目录未清理。");
            var lrcPath = Path.Combine(output, "original-test.lrc");
            File.WriteAllText(lrcPath, "[00:00.00]Aurora测试原创歌词");
            var import = await _controller.ExecuteAsync(new("", [new("import_lrc", LrcPath: lrcPath)]), _controller.Snapshot.Revision, userRequest: "导入 " + lrcPath);
            var lyricWindows = _host.Windows.Where(x => x.Model.Kind == "lyrics").ToArray();
            if (!import.Success || lyricWindows.Length != 2 || lyricWindows.Any(x => x.Line.Text != "Aurora测试原创歌词")) throw new InvalidOperationException("原生歌词导入未同步显示；此验收需已有歌曲的网易云媒体会话。");
            File.WriteAllText(Path.Combine(output, "smoke.json"), JsonSerializer.Serialize(new { passed = true, conversation_only = true, chat_cancellation = true, native_lrc_import = true, plan, report, state, follow, undo, windows = _host.Windows.Select(NativeProbe.Verify) }, JsonData.Options));
            var exit = await _controller.ExecuteAsync(new("", [new("quit")]), _controller.Snapshot.Revision);
            if (!exit.Success) throw new InvalidOperationException(exit.Message);
        }
        catch (Exception error)
        { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private static void VerifyConversationOnly(DependencyObject root)
    {
        if (root is Button button && !(Window.GetWindow(button) is MainWindow main && button == main.MarkToggle) || root is Slider or ComboBox || root is Window { ResizeMode: not ResizeMode.NoResize })
            throw new InvalidOperationException("界面仍然包含手动调整控件。");
        for (var n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++) VerifyConversationOnly(VisualTreeHelper.GetChild(root, n));
    }
    private static void Capture(Window window, string path)
    {
        BitmapSource bitmap;
        if (window is MainWindow main) bitmap = main.CapturePanel();
        else
        {
            var full = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            full.Render(window); bitmap = full;
        }
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    public async Task RunCapturePreviewAsync(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            await Dispatcher.InvokeAsync(() => { UpdateLayout(); foreach (var window in _host.Windows) window.UpdateLayout(); }, System.Windows.Threading.DispatcherPriority.Render);
            VerifyConversationOnly(this); Capture(this, Path.Combine(output, "main.png"));
            foreach (var window in _host.Windows) { NativeProbe.Verify(window); VerifyConversationOnly(window); Capture(window, Path.Combine(output, window.Model.Id + ".png")); }
            File.WriteAllText(Path.Combine(output, "render.json"), JsonSerializer.Serialize(new { rendered = true, conversation_only = true, configured_widgets = _controller.Snapshot.Widgets.Length, rendered_widgets = _host.Windows.Count, main_native = DesktopLayer.Verify(this), windows = _host.Windows.Select(NativeProbe.Verify) }, JsonData.Options));
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    public async Task RunCloseSmokeAsync(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            Closed += (_, _) =>
            {
                var jobs = Path.Combine(output, "data", "ai-jobs");
                var cleaned = _request is null && !IsThinking && _markClock is null && MessageMotionClean && !ThinkingRotation.HasAnimatedProperties && ThinkingRotation.Angle == 0 && MarkScales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1) && (!Directory.Exists(jobs) || !Directory.EnumerateDirectories(jobs).Any());
                File.WriteAllText(Path.Combine(output, "close-smoke.json"), JsonSerializer.Serialize(new { passed = cleaned, waited_for_request_cleanup = cleaned, thinking_stopped_before_close = cleaned, scale_clocks_removed_before_close = cleaned }, JsonData.Options));
            };
            var pending = RunRequestAsync("再加一份歌词");
            await Task.Delay(250);
            Close();
            if (!IsVisible) throw new InvalidOperationException("关闭没有等待请求清理。");
            await pending;
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    public async Task RunHostSmokeAsync(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            async Task Apply(params DesktopAction[] actions)
            {
                var report = await _controller.ExecuteAsync(new("", actions), _controller.Snapshot.Revision);
                if (!report.Success) throw new InvalidOperationException(report.Message);
                await Dispatcher.InvokeAsync(() => { UpdateLayout(); foreach (var window in _host.Windows) window.UpdateLayout(); }, System.Windows.Threading.DispatcherPriority.Render);
            }
            await Apply(new("set_lyrics_count", Count: 2), new("set_cat_count", Count: 1));
            if (_host.Windows.Count(x => x.Model.Kind == "lyrics") != 2) throw new InvalidOperationException("此歌词容器验收需已有歌曲；无媒体会话请运行 --music-visibility-smoke 验证显示生命周期。");
            await Apply(new("move_widget", Target: "lyrics-2", Anchor: "absolute", X: 100, Y: 300), new("set_font", Target: "lyrics-2", FontSize: 28));
            foreach (var window in _host.Windows) { NativeProbe.VerifyPlacement(window); NativeProbe.Verify(window); }
            var beforeRemoval = _controller.Snapshot;
            var catContainer = NativeProbe.Container(_host.Windows.Single(x => x.Model.Id == "cat-1"));
            await Apply(new DesktopAction("set_cat_count", Count: 0));
            if (NativeProbe.IsWindow(catContainer)) throw new InvalidOperationException("删除组件没有销毁自己的原生容器。");
            await Apply(new DesktopAction("undo"));
            if (!_controller.Snapshot.Widgets.SequenceEqual(beforeRemoval.Widgets)) throw new InvalidOperationException("撤销删除没有恢复配置。");
            foreach (var window in _host.Windows) { NativeProbe.VerifyPlacement(window); NativeProbe.Verify(window); }
            var containers = _host.Windows.Select(NativeProbe.Container).ToArray();
            await Apply(new("set_cat_count", Count: 0), new("set_lyrics_count", Count: 0));
            if (_host.Windows.Count != 0 || containers.Any(NativeProbe.IsWindow)) throw new InvalidOperationException("清空组件没有释放容器。");
            File.WriteAllText(Path.Combine(output, "host-smoke.json"), JsonSerializer.Serialize(new { passed = true, native_move = true, native_container_deleted = true, undo_recreates_widget = true, clear_widgets_releases_containers = true, main_native = DesktopLayer.Verify(this) }, JsonData.Options));
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    public async Task RunDesktopSmokeAsync(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            var report = await _controller.ExecuteAsync(new("", [new("set_lyrics_count", Count: 2), new("set_cat_count", Count: 1)]), _controller.Snapshot.Revision);
            if (!report.Success) throw new InvalidOperationException(report.Message);
            await Dispatcher.InvokeAsync(() => { UpdateLayout(); foreach (var window in _host.Windows) window.UpdateLayout(); }, System.Windows.Threading.DispatcherPriority.Render);
            var desktop = await DesktopProbe.VerifyAsync(this, _host.Windows);
            Capture(this, Path.Combine(output, "main.png"));
            foreach (var window in _host.Windows) Capture(window, Path.Combine(output, window.Model.Id + ".png"));
            File.WriteAllText(Path.Combine(output, "desktop-smoke.json"), JsonSerializer.Serialize(desktop, JsonData.Options));
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
