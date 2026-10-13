using System.Text.Encodings.Web;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Semantic context belongs to this planner instance; it is never a desktop setting.
internal sealed class PlannerConversation
{
    internal const int MaxTurns = 12;
    internal const int MaxCharacters = 32_768;
    private readonly List<Turn> _turns = [];
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions Options = new(JsonData.Options)
    { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private sealed record Turn(string Request, string Reply, string PlannedActions, string Outcome);
    private static string Limit(string value, int length) => value.Length <= length ? value : value[..length] + "…（较早内容已缩短）";

    public string Describe() { lock (_gate) return Serialize(); }
    public void Remember(string request, ActionPlan plan) => Add(new(Limit(request, 2000), Limit(plan.Reply ?? "", 1000),
        Limit(JsonSerializer.Serialize(plan.Actions, Options), 1000), plan.Actions.Length == 0 ? "工具轮正常结束，没有本地组件动作。" : "已规划，本地动作尚未执行。"));
    public void RememberFailure(string request, string outcome) => Add(new(Limit(request, 2000), "", "[]", Limit(outcome, 1000)));
    public void RecordOutcome(string request, string outcome)
    {
        lock (_gate)
        {
            if (_turns.Count == 0 || _turns[^1].Request != Limit(request, 2000)) return;
            _turns[^1] = _turns[^1] with { Outcome = Limit(outcome, 1000) };
            Trim();
        }
    }
    public void Clear() { lock (_gate) _turns.Clear(); }
    private void Add(Turn turn) { lock (_gate) { _turns.Add(turn); Trim(); } }
    private string Serialize() => JsonSerializer.Serialize(_turns, Options);
    private void Trim()
    {
        while (_turns.Count > MaxTurns || (_turns.Count > 1 && Serialize().Length > MaxCharacters)) _turns.RemoveAt(0);
    }
}
