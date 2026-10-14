using System.Text.Encodings.Web;
using System.Text.Json;
using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Semantic context belongs to this planner instance; it is never a desktop setting.
internal sealed class PlannerConversation
{
    private readonly List<Turn> _turns = [];
    private readonly object _gate = new();
    private readonly ConversationFile<Turn[]>? _file;
    private readonly string? _archiveRoot;
    public string Warning => _file?.Warning ?? "";
    private static readonly JsonSerializerOptions Options = new(JsonData.Options)
    { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private sealed record Turn(string Request, string Reply, string PlannedActions, string Outcome, bool Pending = false);
    public PlannerConversation(string? dataRoot = null)
    {
        if (dataRoot is null) return;
        _archiveRoot = Path.Combine(dataRoot, "archive");
        _file = new(Path.Combine(dataRoot, "planner-context.json"), "AI上下文", long.MaxValue,
            turns => turns.All(turn => turn is not null && turn.Request is not null &&
                turn.Reply is not null && turn.PlannedActions is not null && turn.Outcome is not null));
        foreach (var turn in _file.Load([]))
            _turns.Add(turn.Pending ? turn with { Pending = false, Outcome = "上次运行在该请求完成前结束，执行结果未确认；不能假定系统操作成功或回滚。" } : turn);
    }

    public string Describe() { lock (_gate) return Serialize(); }
    public void Begin(string request) => Add(new(request, "", "[]", "请求已接收，执行结果尚未确认。", true));
    public void Remember(string request, ActionPlan plan) => CompleteOrAdd(new(request, plan.Reply ?? "",
        JsonSerializer.Serialize(plan.Actions, Options), plan.Actions.Length == 0 ? "工具轮正常结束，没有本地组件动作。" : "已规划，本地动作尚未执行。", plan.Actions.Length != 0));
    public void RememberFailure(string request, string outcome) => CompleteOrAdd(new(request, "", "[]", outcome));
    public void RecordOutcome(string request, string outcome)
    {
        lock (_gate)
        {
            if (_turns.Count == 0 || _turns[^1].Request != request) return;
            _turns[^1] = _turns[^1] with { Outcome = outcome, Pending = false };
            Save();
        }
    }
    public void Clear() { lock (_gate) { _turns.Clear(); Save(); } }
    public void StartNew()
    {
        lock (_gate)
        {
            if (Warning.Contains("无法恢复", StringComparison.Ordinal)) throw new IOException(Warning + "未重置对话。");
            if (_turns.Count > 0 && _archiveRoot is not null)
            {
                var archive = new ConversationFile<Turn[]>(Path.Combine(_archiveRoot, DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json"),
                    "对话归档", long.MaxValue, turns => turns.All(turn => turn is not null));
                if (!archive.TrySave([.. _turns])) throw new IOException(archive.Warning + "未重置对话。");
            }
            if (_file is not null && !_file.TrySave([])) throw new IOException(_file.Warning + "未重置对话。");
            _turns.Clear();
        }
    }
    private void Add(Turn turn) { lock (_gate) { _turns.Add(turn); Save(); } }
    private void CompleteOrAdd(Turn turn)
    {
        lock (_gate)
        {
            if (_turns.Count > 0 && _turns[^1].Pending && _turns[^1].Request == turn.Request) _turns[^1] = turn;
            else _turns.Add(turn);
            Save();
        }
    }
    private void Save() => _file?.TrySave([.. _turns]);
    private string Serialize() => JsonSerializer.Serialize(_turns, Options);
}
