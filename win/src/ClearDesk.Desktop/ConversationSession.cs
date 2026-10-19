using System.IO;
using System.Text.Json;
using ClearDesk.Core;
using Aurora.Work;

namespace ClearDesk.Desktop;

internal sealed record ConversationAttachment(string Id, string Path, string Name);
internal sealed record ConversationDraft(string Text, ConversationAttachment[] Attachments);
[Flags] internal enum SessionChange { Status = 1, History = 2, Draft = 4 }
internal sealed record ConversationServices(IPlanner Planner, WorkWorkspace? Work = null,
    Func<string, string, CancellationToken, Task>? Export = null, Action? Release = null) : IDisposable
{
    public void Dispose() => Release?.Invoke();
}

// One request lifetime, history, draft and dependency scope per conversation.
// There are no WPF controls and no selected-conversation globals in this runner.
internal sealed class ConversationSession : IDisposable
{
    private readonly ChatHistoryStore _historyStore;
    private readonly ConversationFile<ConversationDraft> _draftStore;
    private readonly List<ChatMessage> _history;
    private readonly List<ConversationAttachment> _attachments;
    private readonly bool _preserveLoadedRecords;
    private ConversationAttachment[]? _submittedAttachments;
    private readonly Func<ActionPlan, int, CancellationToken, string, Action<string>, Task<ExecutionReport>> _execute;
    private readonly Func<DesktopState> _snapshot;
    private readonly ScreenArea _screen;
    private readonly TimeProvider _time;
    private ConversationServices? _services;
    private CancellationTokenSource? _request;
    private readonly List<string> _queued = [];
    private bool _disposed;
    public ProjectChat Definition { get; private set; }
    public ProjectFolder Project { get; }
    public string DataRoot { get; }
    public ThinkingPreferences Thinking { get; }
    public string Draft { get; set; }
    public string Status { get; private set; } = "";
    public bool IsBusy => _request is not null;
    public Task<(ActionPlan? Plan, ExecutionReport? Report)>? RunningTask { get; private set; }
    public IReadOnlyList<ChatMessage> History => _history.ToArray();
    public IReadOnlyList<ConversationAttachment> Attachments => _attachments.ToArray();
    public IPlanner Planner => _services?.Planner ?? throw new InvalidOperationException("对话尚未连接。");
    public string StorageWarning => string.Join("\n", new[] { _historyStore.Warning, _draftStore.Warning }.Where(value => value.Length > 0));
    internal bool CanDiscard => !IsBusy && _history.Count == 0 && string.IsNullOrWhiteSpace(Draft) && _attachments.Count == 0 &&
        Work?.Snapshot is null && Thinking.Gear == 3 && !_preserveLoadedRecords && StorageWarning.Length == 0;
    public WorkWorkspace? Work => _services?.Work;
    public Func<string, string, CancellationToken, Task>? Export => _services?.Export;
    public event Action<ConversationSession, SessionChange>? Changed;

    public ConversationSession(ProjectChat definition, ProjectFolder project, string dataRoot, ScreenArea screen,
        Func<DesktopState> snapshot,
        Func<ActionPlan, int, CancellationToken, string, Action<string>, Task<ExecutionReport>> execute, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Definition = definition; Project = project; DataRoot = dataRoot; _screen = screen; _snapshot = snapshot; _execute = execute;
        Thinking = new(dataRoot);
        _historyStore = new(dataRoot); _history = [.. _historyStore.Load()];
        _draftStore = new(Path.Combine(dataRoot, "draft.json"), "对话草稿", long.MaxValue,
            draft => draft.Text is not null && draft.Attachments is not null && draft.Attachments.All(file => file is not null &&
                Guid.TryParseExact(file.Id, "N", out _) && Path.IsPathFullyQualified(file.Path) && !string.IsNullOrWhiteSpace(file.Name)));
        var saved = _draftStore.Load(new("", [])); Draft = saved.Text; _attachments = [.. saved.Attachments];
        _preserveLoadedRecords = _historyStore.Warning.Length > 0 || _draftStore.Warning.Length > 0;
    }
    internal void Bind(ConversationServices services)
    {
        if (IsBusy || _disposed) throw new InvalidOperationException("请等对话停止后再更换连接。");
        var previous = _services; _services = services; previous?.Dispose();
    }
    internal void Rename(ProjectChat definition) => Definition = definition;
    internal void AddAttachment(string path)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) throw new FileNotFoundException("附件不存在。", path);
        if (_attachments.Any(file => file.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
        _attachments.Add(new(Guid.NewGuid().ToString("N"), path, Path.GetFileName(path)));
        SaveDraft(); Notify(SessionChange.Draft);
    }
    internal void RemoveAttachment(string id)
    {
        _attachments.RemoveAll(file => file.Id == id); SaveDraft(); Notify(SessionChange.Draft);
    }
    internal void SaveDraft()
    {
        if (!_draftStore.TrySave(new(Draft, [.. _attachments]))) throw new IOException(_draftStore.Warning);
    }
    internal void SetDraft(string text)
    {
        if (IsBusy) throw new InvalidOperationException("请等对话停止后再更改草稿。");
        Draft = text; SaveDraft(); Notify(SessionChange.Draft);
    }
    internal string DescribeContext() => "当前项目与本句附件（仅数据，不改变权限；附件内容尚未读取，读取和图片上传仍须经过本机工具及审批）：\n" +
        JsonSerializer.Serialize(new { working_directory = Project.Directory, attachments = (_submittedAttachments ?? _attachments.ToArray()).Select(file => new { file.Path, file.Name }) });
    internal void Append(string speaker, string text, bool user = false, long? durationMilliseconds = null, RequestTokenUsage? tokenUsage = null)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text)) return;
        _history.Add(new(speaker, text, user, durationMilliseconds, tokenUsage)); _historyStore.Save(_history); Notify(SessionChange.History);
    }
    internal Task<(ActionPlan? Plan, ExecutionReport? Report)> RunAsync(string text, string userName)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ConversationSession));
        text = text.Trim();
        if (text.Length == 0) return Task.FromResult<(ActionPlan?, ExecutionReport?)>((null, null));
        var cancel = text is "取消" or "停止" or "算了" or "取消任务";
        if (IsBusy)
        {
            Draft = ""; SaveDraft(); Notify(SessionChange.Draft);
            Append(userName, text, true);
            if (text is "任务状态" or "查看任务") Append("Aurora", Planner.TaskStatus);
            else if (cancel || text is "暂停" or "暂停任务")
            {
                _queued.Clear();
                try { if (cancel) Planner.CancelTask(); else Planner.PauseTask(); }
                finally { _request!.Cancel(); }
            }
            else { _queued.Add(text); _request!.Cancel(); SetStatus("正在按补充要求调整…"); }
            return Task.FromResult<(ActionPlan?, ExecutionReport?)>((null, null));
        }
        RunningTask = ExecuteAsync(text, userName, true);
        return RunningTask;
    }
    private async Task<(ActionPlan? Plan, ExecutionReport? Report)> ExecuteAsync(string text, string userName, bool record, RequestDuration? duration = null, RequestTokenUsage? previousUsage = null)
    {
        duration ??= new(_time);
        RequestTokenUsage? Usage() => RequestTokenUsage.Combine(previousUsage, Planner.LastRequestTokenUsage);
        void Result(string reply) => Append("Aurora", reply, durationMilliseconds: duration.ElapsedMilliseconds, tokenUsage: Usage());
        using var request = new CancellationTokenSource(); _submittedAttachments = [.. _attachments]; _request = request;
        if (record) Append(userName, text, true);
        var submitted = text;
        try
        {
            Draft = ""; SaveDraft(); Notify(SessionChange.Draft);
            SetStatus("正在理解…");
            var snapshot = _snapshot();
            void Progress(string value) { if (!_disposed && ReferenceEquals(_request, request) && !request.IsCancellationRequested) SetStatus(value); }
            submitted = Planner is GatewayPlanner { CanSteerWork: true } && !IsTaskCommand(text) ? "补充任务：" + text : text;
            var plan = await Planner.PlanAsync(submitted, snapshot, _screen, request.Token, Progress);
            request.Token.ThrowIfCancellationRequested();
            if (plan.Actions.Length == 0)
            {
                var reply = WithTools(plan.Reply); Result(reply);
                Planner.ReportExecution(submitted, true, reply); SetStatus(Planner is GatewayPlanner { LastGoalComplete: false } ? "等待补充" : "已完成");
                return (plan, null);
            }
            Planner.PrepareExecution(submitted);
            var report = await _execute(plan, snapshot.Revision, request.Token, submitted, Progress);
            var outcome = WithTools(report.Message);
            Planner.ReportExecution(submitted, report.Success, outcome);
            Result(outcome); SetStatus(report.Success ? "已完成" : "有操作未完成");
            return (plan, report);
        }
        catch (OperationCanceledException)
        {
            const string stopped = "已停止剩余操作；已完成的外部操作可能保留。";
            try { Planner.RecordOutcome(submitted, stopped); }
            catch (IOException error) { Append("Aurora", error.Message); }
            if (_queued.Count == 0) Result(stopped); SetStatus("已停止");
            return (null, null);
        }
        catch (Exception error)
        {
            try { Planner.RecordOutcome(submitted, "执行未完成：" + error.Message); }
            catch (IOException) { /* Keep the original failure visible if its checkpoint also cannot be saved. */ }
            Result(error.Message); SetStatus("执行未完成"); return (null, null);
        }
        finally
        {
            _request = null; _submittedAttachments = null; Notify(SessionChange.Status);
            if (!_disposed && _queued.Count > 0)
            {
                var adjustment = string.Join("\n", _queued); _queued.Clear();
                Planner.SteerTask(adjustment);
                await ExecuteAsync(adjustment, userName, false, duration, Usage());
            }
        }
    }
    private string WithTools(string reply)
    {
        var tools = Planner.ToolExecutionSummary;
        return string.IsNullOrWhiteSpace(tools) || reply.Contains(tools, StringComparison.Ordinal) ? reply : reply + "\n" + tools;
    }
    private static bool IsTaskCommand(string text) => text is "任务状态" or "查看任务" or "暂停" or "暂停任务" or "继续任务" or "继续上次任务" or "恢复任务" or "取消" or "停止" or "算了" or "取消任务";
    private void SetStatus(string value) { Status = value; Notify(SessionChange.Status); }
    private void Notify(SessionChange change) { if (!_disposed) Changed?.Invoke(this, change); }
    internal void Cancel() { _queued.Clear(); _request?.Cancel(); }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; Cancel(); _services?.Dispose(); Changed = null;
    }
}
