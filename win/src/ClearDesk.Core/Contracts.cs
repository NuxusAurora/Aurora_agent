using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClearDesk.Core;

public sealed record WidgetDocument(string Title, string Html, double Width, double Height);
public sealed record Widget(string Id, string Kind, double X, double Y, double FontSize = 20, string Color = "#243443", bool Pinned = false, string Appearance = "light", [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WidgetDocument? Document = null);
public sealed record DesktopState(int Version, int Revision, Widget[] Widgets)
{
    public static DesktopState Initial => new(1, 0, [new("lyrics-1", "lyrics", 36, 80)]);
    public DesktopState Copy() => this with { Widgets = [.. Widgets] };
}
public sealed record ScreenArea(double X, double Y, double Width, double Height);
public sealed record DesktopAction(
    string Kind, string? Target = null, int? Count = null, string? Anchor = null,
    string? Reference = null, double? X = null, double? Y = null, double? FontSize = null,
    string? Color = null, bool? Enabled = null, string? Url = null, string? App = null, string? LrcPath = null, string[]? Items = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WidgetDocument? Document = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ScreenArea[]? AvoidAreas = null);
public sealed record ActionPlan(string Reply, DesktopAction[] Actions);
public sealed record ActionResult(string Kind, bool Success, string Message);
public sealed record ExecutionReport(ActionResult[] Results)
{
    public bool Success => Results.All(x => x.Success);
    public string Message => string.Join("\n", Results.Select(x => (x.Success ? "✓ " : "未完成：") + x.Message));
}

public interface IPlanner
{
    // Last PlanAsync execution segment, including every received model/correction turn.
    RequestTokenUsage? LastRequestTokenUsage => null;
    Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation);
    Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation, Action<string>? progress)
        => PlanAsync(request, state, screen, cancellation);
    bool SteerTask(string adjustment) => false;
    // UI reports observed execution results, independently of its visual transcript.
    void RecordOutcome(string request, string outcome) { }
    void PrepareExecution(string request) { }
    void ReportExecution(string request, bool success, string outcome) => RecordOutcome(request, outcome);
    void PauseTask() { }
    void CancelTask() { }
    string TaskStatus => "没有待继续的任务。";
    void ResetConversation() { }
    void BeginTask() => ResetConversation();
    string ConversationWarning => "";
    string ToolExecutionSummary => "";
}
public sealed record RequestTokenUsage(long TotalTokens, bool IsComplete = true)
{
    public static RequestTokenUsage? Combine(RequestTokenUsage? previous, RequestTokenUsage? current) =>
        previous is null ? current : current is null ? previous with { IsComplete = false } :
        new(checked(previous.TotalTokens + current.TotalTokens), previous.IsComplete && current.IsComplete);
}
public interface IStateStore { void Save(DesktopState state); }
public interface IWidgetHost { void Apply(DesktopState state); }
public interface IExternalActions
{
    ActionPlan ExpandPlan(ActionPlan plan, DesktopState state, ScreenArea screen) => plan;
    void ValidatePlan(ActionPlan plan) { }
    Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation);
}

public static class JsonData
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };
}
