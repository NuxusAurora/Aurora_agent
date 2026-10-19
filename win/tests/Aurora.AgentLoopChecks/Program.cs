using System.Net;
using System.Text.Json;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

var root = Path.GetFullPath(args.LastOrDefault() ?? throw new ArgumentException("Use an isolated output directory."));
Directory.CreateDirectory(root);
var checks = new List<string>();
void Check(bool result, string description) { if (!result) throw new Exception(description); checks.Add(description); }
void Reject(Action action, string description) { try { action(); throw new Exception("Expected rejection: " + description); } catch (Exception e) when (e is InvalidOperationException or IOException or InvalidDataException or ArgumentException) { checks.Add(description); } }
if (args.Contains("--restart-write"))
{
    var journal = new TaskJournal(root); journal.Start("跨进程恢复原目标"); journal.Before(new("started", "write_file", "{\"path\":\"a.txt\",\"content\":\"a\",\"overwrite\":false}"));
    Console.WriteLine("Pending checkpoint written; no tool executed."); return;
}
if (args.Contains("--restart-read"))
{
    var journal = new TaskJournal(root); var task = journal.Resume();
    Check(task.Request == "跨进程恢复原目标" && task.Steps.Single().State == "unconfirmed", "cross-process restart preserves unknown operation without replay");
    File.WriteAllText(Path.Combine(root, "restart.json"), JsonSerializer.Serialize(checks)); Console.WriteLine("PASS restart"); return;
}
var data = Path.Combine(root, "journal");
var interruptedTaskbar = new TaskJournal(Path.Combine(root, "taskbar-interruption")); interruptedTaskbar.Start("设置任务栏自动隐藏");
interruptedTaskbar.Before(new("taskbar", "set_taskbar_autohide", "{\"enabled\":true}")); interruptedTaskbar.Resume();
Check(!interruptedTaskbar.IsFreshObservation(new("wrong", "read_file", "{\"path\":\"unrelated.txt\"}"), "") && interruptedTaskbar.IsFreshObservation(new("right", "read_taskbar_state", "{}"), ""), "interrupted taskbar requires real taskbar observation, not unrelated file reads");
var interruptedDock = new TaskJournal(Path.Combine(root, "dock-interruption")); interruptedDock.Start("固定最近软件");
interruptedDock.Before(new("dock", "pin_recent_apps", "{\"count\":8,\"appearance\":\"light\"}")); interruptedDock.Resume();
Check(!interruptedDock.IsFreshObservation(new("wrong", "read_taskbar_state", "{}"), "") && interruptedDock.IsFreshObservation(new("right", "read_recent_apps", "{}"), ""), "interrupted dock requires fresh dock/candidate observation, not unrelated taskbar reads");
await MemoryLibraryChecks.Run(root, Check);
await MarkdownMemoryChecks.Run(root, Check);
await SteeringChecks.Run(root, Check);
await ActivityProgressChecks.Run(root, Check);
await ApprovalContextChecks.Run(root, Check);
await ToolSummaryChecks.Run(root, Check);
MechanicalThrottleChecks.Run(Check);
await ExternalApiSourceChecks.Run(root, Check);
await ProjectConversationChecks.Run(root, Check);
await TaskDurationChecks.Run(root, Check);
await TaskTokenUsageChecks.Run(root, Check);
ReplyChoiceChecks.Run(Check);
var first = new TaskJournal(data); first.Start("原始目标"); first.Before(new("c1", "read_file", "{\"path\":\"a.txt\"}"));
var restored = new TaskJournal(data); var resumed = restored.Resume();
Check(resumed.Steps.Single().State == "unconfirmed" && resumed.Request == "原始目标", "unknown checkpoint is retained, never replayed as success");
Reject(() => restored.Before(new("c1", "read_file", "{\"path\":\"a.txt\"}")), "duplicate operation identity cannot replay");
restored.Set("paused", "waiting"); Check(new TaskJournal(data).Current!.Status == "paused", "pause survives restart");
restored.Set("cancelled"); Reject(() => restored.Resume(), "cancelled task cannot resume");
var saves = 0; var failure = new TaskJournal(Path.Combine(root, "storage-fail"), _ => ++saves == 1); failure.Start("保存失败测试");
Reject(() => failure.Before(new("never", "read_file", "{\"path\":\"a\"}")), "checkpoint failure prevents operation start");
Check(failure.Current!.Steps.Length == 0, "failed save cannot publish in-memory progress");
var partial = new TaskJournal(Path.Combine(root, "partial")); partial.Start("写后中断"); partial.Before(new("write", "write_file", "{\"path\":\"target.txt\",\"content\":\"a\",\"overwrite\":true}"));
partial.After(new("write", false, "写入后超时", FailureKind: "timeout"), "");
Check(partial.Current!.NeedsObservation && !partial.IsFreshObservation(new("wrong", "read_file", "{\"path\":\"other.txt\"}"), ""), "partial file failure requires reading the same target");
Check(partial.IsFreshObservation(new("correct", "read_file", "{\"path\":\"target.txt\"}"), ""), "same-file observation can resolve unknown write state");
partial.Observed(); Check(!partial.Current.NeedsObservation && partial.Current.Steps[0].State == "reobserved", "reobservation records knowledge without claiming old operation succeeded");
Check(partial.ReadSteps(0, 10).Length < 16384, "durable progress page respects tool result bound");
var corruption = Path.Combine(root, "corrupt", "tasks"); Directory.CreateDirectory(corruption);
File.WriteAllText(Path.Combine(corruption, "checkpoints.json"), "broken"); File.WriteAllText(Path.Combine(corruption, "checkpoints.json.bak"), "broken");
Reject(() => new TaskJournal(Path.Combine(root, "corrupt")).Start("不要覆盖"), "corrupt task state fails closed and is preserved");

using var handler = new PlanningHandler(70);
using var http = new HttpClient(handler);
var runtime = new FixtureRuntime();
var planner = new GatewayPlanner(new(http, new("https://gateway.test/"), "synthetic"), Path.Combine(root, "long"), () => AgentVariant.Light, tools: runtime);
var plan = await planner.PlanAsync("执行十一步并验证", DesktopState.Initial, new(0, 0, 1600, 1000), default);
Check(runtime.Calls == 70 && handler.Requests == 71 && plan.Reply == "完成", "more than sixty-four tool rounds reach a verified final plan");
Check(handler.MaximumHistory == 70 && handler.SawDurableSummary, "full tool history reaches the provider without window rotation");
planner.ReportExecution("执行十一步并验证", true, "真实执行成功");
Check(new TaskJournal(Path.Combine(root, "long")).Current is null, "task completes only after actual execution feedback");
planner.CancelTask(); Check(planner.TaskStatus.Contains("已完成"), "later cancellation cannot relabel a completed task");
var requests = handler.Requests; await planner.PlanAsync("任务状态", DesktopState.Initial, new(0, 0, 1600, 1000), default);
Check(requests == handler.Requests, "status query needs no model request");
using var duplicateHandler = new PlanningHandler(3) { Duplicate = true }; using var duplicateHttp = new HttpClient(duplicateHandler);
var duplicateRuntime = new FixtureRuntime(); var duplicatePlanner = new GatewayPlanner(new(duplicateHttp, new("https://gateway.test/"), "synthetic"), Path.Combine(root, "duplicate"), () => AgentVariant.Light, tools: duplicateRuntime);
try { await duplicatePlanner.PlanAsync("防止重放", DesktopState.Initial, new(0, 0, 1600, 1000), default); Check(false, "duplicate rejected"); }
catch (InvalidDataException) { Check(duplicateRuntime.Calls == 1, "duplicate provider call is rejected before a second execution"); }
using var waitingHandler = new PlanningHandler(0) { Complete = false }; using var waitingHttp = new HttpClient(waitingHandler);
var waitingPlanner = new GatewayPlanner(new(waitingHttp, new("https://gateway.test/"), "synthetic"), Path.Combine(root, "waiting"), () => AgentVariant.Light);
await waitingPlanner.PlanAsync("需要补充", DesktopState.Initial, new(0, 0, 1600, 1000), default); waitingPlanner.ReportExecution("需要补充", true, "等待输入");
Check(new TaskJournal(Path.Combine(root, "waiting")).Current?.Status == "paused", "clarification cannot mark original goal complete");
var unknownRoot = Path.Combine(root, "unknown"); var unknown = new TaskJournal(unknownRoot); unknown.Start("不能假定完成"); unknown.Before(new("pending", "read_file", "{\"path\":\"fixture.txt\"}"));
using var unknownHandler = new PlanningHandler(0); using var unknownHttp = new HttpClient(unknownHandler);
var unknownPlanner = new GatewayPlanner(new(unknownHttp, new("https://gateway.test/"), "synthetic"), unknownRoot, () => AgentVariant.Light, tools: new FixtureRuntime());
try { await unknownPlanner.PlanAsync("继续任务", DesktopState.Initial, new(0, 0, 1600, 1000), default); Check(false, "unknown completion rejected"); }
catch (InvalidOperationException) { Check(true, "provider success cannot replace required post-interruption observation"); }
using var observedHandler = new PlanningHandler(1); using var observedHttp = new HttpClient(observedHandler);
var observedPlanner = new GatewayPlanner(new(observedHttp, new("https://gateway.test/"), "synthetic"), unknownRoot, () => AgentVariant.Light, tools: new FixtureRuntime());
await observedPlanner.PlanAsync("继续任务", DesktopState.Initial, new(0, 0, 1600, 1000), default);
observedPlanner.ReportExecution("旧请求", true, "假完成"); Check(new TaskJournal(unknownRoot).Current is not null, "late report from a different request cannot complete current goal");
observedPlanner.ReportExecution("继续任务", true, "已观测当前状态"); Check(new TaskJournal(unknownRoot).Current is null, "explicit resume completes only after fresh observation and matching feedback");

var oldNames = JsonSerializer.Serialize(NativeToolCatalog.DefinitionsFor(false));
Check(!oldNames.Contains("browser_open") && !oldNames.Contains("observe_window"), "old capabilities do not advertise interaction tools");
Reject(() => NativeToolCatalog.ValidateMode([new("x", "browser_open", "{\"url\":\"https://example.com\"}")], true), "browser capability mismatch rejects execution");
NativeToolCatalog.ValidateMode([new("x", "browser_open", "{\"url\":\"https://example.com\"}")], true, browser: true);
Check(!GatewayValidation.TaskPlan("{\"reply\":\"waiting\",\"actions\":[]}").Complete, "legacy final JSON cannot silently complete durable task");
Reject(() => GatewayValidation.TaskPlan("{\"reply\":\"bad\",\"actions\":[],\"task_complete\":\"yes\"}"), "task completion requires actual boolean");

var proof = new InteractionVerification(); var before = Path.Combine(root, "before.png"); var after = Path.Combine(root, "after.png");
proof.Record("observe_window", JsonSerializer.Serialize(new { path = before, verification_target = "window:42" })); proof.Uploaded(before);
Reject(() => proof.RequireSeen(before), "image is not seen before a later model turn");
proof.ModelTurnCompleted(); proof.RequireSeen(before);
proof.Record("click_window", "{\"verification_target\":\"window:42\"}");
Reject(() => proof.RequirePostAction(before), "pre-action screenshot cannot verify later mutation");
proof.Record("observe_window", JsonSerializer.Serialize(new { path = after, verification_target = "window:42" })); proof.Uploaded(after); proof.ModelTurnCompleted(); proof.RequirePostAction(after);
proof.Record("verify_visual", "{\"verification_target\":\"window:42\",\"verified\":true}");
Check(proof.Pending.Length == 0, "fresh reviewed post-action evidence clears pending verification");
proof.Restore("browser:prior"); Check(proof.Pending == "browser:prior", "pending verification survives explicit restore"); proof.Reset();
Check(proof.Pending.Length == 0, "request cleanup releases evidence state");
File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed = true, count = checks.Count, checks }, JsonData.Options));
Console.WriteLine($"PASS {checks.Count} agent-loop checks");

sealed class FixtureRuntime : INativeLocalToolRuntime
{
    public int Calls;
    public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation) { Calls++; return Task.FromResult(new LocalToolResult(call.Id, true, "真实读回：" + call.Id)); }
    public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation) => Task.FromResult<IAsyncDisposable>(new Scope());
    private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
sealed class PlanningHandler(int rounds) : HttpMessageHandler
{
    public int Requests, MaximumHistory; public bool Duplicate, SawDurableSummary, Complete = true;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        var input = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options)!;
        MaximumHistory = Math.Max(MaximumHistory, input.ToolHistory?.Length ?? 0); SawDurableSummary |= input.Conversation.Contains("当前轮用户输入") || input.Conversation.Contains("持久任务目标");
        var index = Requests++; var reply = index < rounds ? new GatewayReply(new("", []), 1, [new(Duplicate ? "repeat" : "step" + index, "read_file", "{\"path\":\"fixture.txt\"}")]) : new GatewayReply(new("完成", []), 1, TaskComplete: Complete);
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reply, JsonData.Options)) };
    }
}
namespace ClearDesk.Desktop { public enum AgentVariant { Light, Pro } }
