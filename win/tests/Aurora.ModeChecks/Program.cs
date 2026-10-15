using System.Net;
using System.Text.Json;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

var root = Path.GetFullPath(args.Single());
Directory.CreateDirectory(root);
var count = 0;
void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS " + label); count++; }
var light = AgentModePaths.DataRoot(root, AgentVariant.Light);
var pro = AgentModePaths.DataRoot(root, AgentVariant.Pro);
new ChatHistoryStore(root).Save([new("你", "旧混合历史", true)]);
new ChatHistoryStore(light).Save([new("你", "Light专属", true)]);
new ChatHistoryStore(pro).Save([new("你", "Pro专属", true)]);
Check(new ChatHistoryStore(light).Load().Single().Text == "Light专属" && new ChatHistoryStore(pro).Load().Single().Text == "Pro专属", "mode histories survive reopen independently");
Check(new ChatHistoryStore(root).Load().Single().Text == "旧混合历史", "legacy mixed history remains untouched");
new UserMemoryStore(light).Apply("以后叫我小明", [new("upsert", "preference", "以后叫我小明")]);
Check(new UserMemoryStore(pro).Snapshot().Length == 0, "long term memory does not cross modes");
var journal = new TaskJournal(light); journal.Start("整理文件");
Check(new TaskJournal(pro).Current is null, "checkpoint identity does not cross modes");
using var lt = new NativeToolRuntime(light, protectedRoots: [root]);
using var pt = new NativeToolRuntime(pro, protectedRoots: [root]);
File.WriteAllText(Path.Combine(lt.Workspace, "sample.txt"), "light-file");
File.WriteAllText(Path.Combine(pt.Workspace, "sample.txt"), "pro-file");
var read = new LocalToolCall("r", "read_file", "{\"path\":\"sample.txt\"}");
var lr = await lt.ExecuteAsync("读取文件", read, default);
var pr = await pt.ExecuteAsync("读取文件", read, default);
Check(lr.Success && pr.Success && lr.Output.Contains("light-file") && !lr.Output.Contains("pro-file") && pr.Output.Contains("pro-file"), "relative files resolve inside each mode workspace");
try
{
    var denied = await lt.ExecuteAsync("读取Pro私有文件", new("cross", "read_file", JsonSerializer.Serialize(new { path = Path.Combine(pt.Workspace, "sample.txt") })), default);
    Check(!denied.Success, "cross mode private data rejected");
}
catch (UnauthorizedAccessException) { Check(true, "cross mode private data rejected"); }
Check(AgentRolePolicy.AllowsTool("light", "run_shell") && AgentRolePolicy.AllowsTool("light", "browser_open") && AgentRolePolicy.AllowsTool("light", "set_wallpaper"), "Light retains daily file, browser and desktop operations");
Check(!NativeToolCatalog.Names.Where(NativeToolCatalog.IsWork).Any(name => AgentRolePolicy.AllowsTool("light", name)), "Light cannot use Pro work tools");
Check(!AgentRolePolicy.AllowsTool("pro", "set_wallpaper") && !AgentRolePolicy.AllowsTool("pro", "pin_recent_apps") && AgentRolePolicy.AllowsTool("pro", "run_shell"), "Pro coding tools exclude desktop management");
using var handler = new Handler(); using var http = new HttpClient(handler);
var rt = new Runtime();
GatewayPlanner Planner(AgentVariant mode) => new(new(http, new("https://fixture.invalid/"), "fixture"),
    AgentModePaths.DataRoot(root, mode), () => mode, tools: rt);
var lp = Planner(AgentVariant.Light); var pp = Planner(AgentVariant.Pro);
await lp.PlanAsync("记住Light这轮", DesktopState.Initial, new(0, 0, 1200, 800), default);
lp.ReportExecution("记住Light这轮", true, "Light实际结果");
await pp.PlanAsync("实现排序算法", DesktopState.Initial, new(0, 0, 1200, 800), default);
Check(handler.Last!.Variant == "pro" && !handler.Last.Conversation.Contains("Light实际结果") && !handler.Last.DesktopCreationAvailable, "Pro planning has independent context and no desktop creation capability");
pp.ReportExecution("实现排序算法", true, "Pro独有排序结果");
await lp.PlanAsync("Light继续聊", DesktopState.Initial, new(0, 0, 1200, 800), default);
Check(handler.Last!.Conversation.Contains("Light实际结果") && !handler.Last.Conversation.Contains("Pro独有排序结果") &&
    !handler.Last.Conversation.Contains("实现排序算法"), "Pro conversation never enters Light planning context");
await Planner(AgentVariant.Pro).PlanAsync("Pro重开后继续聊", DesktopState.Initial, new(0, 0, 1200, 800), default);
Check(handler.Last!.Conversation.Contains("Pro独有排序结果") && !handler.Last.Conversation.Contains("Light继续聊") &&
    !handler.Last.Conversation.Contains("Light实际结果"), "reopened Pro preserves only its own planning context");
var desktop = new DesktopState(1, 7, [new("custom-1", "custom", 20, 20,
    Document: new("桌面动画", "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", 300, 200))]);
foreach (var request in new[] { "帮我用svg画一个鹈鹕骑自行车的动画", "什么意思", "你好" })
{
    await pp.PlanAsync(request, desktop, new(0, 0, 1200, 800), default);
    Check(handler.Last!.Request == request && handler.Last.State.Widgets.Length == 0 &&
        !handler.Last.DesktopCreationAvailable, "Pro reaches gateway with existing custom widget: " + request);
    pp.ReportExecution(request, true, "已回复");
}
Check(desktop.Revision == 7 && desktop.Widgets.Single().Document!.Title == "桌面动画", "Pro projection preserves actual desktop state");
using (var lightTools = new NativeToolRuntime(Path.Combine(root, "light-capability"), wallpaper: new Wallpaper()))
{
    var lightPlanner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "fixture"),
        Path.Combine(root, "light-planner"), () => AgentVariant.Light, tools: lightTools);
    await lightPlanner.PlanAsync("你好", desktop, new(0, 0, 1200, 800), default);
    Check(handler.Last!.DesktopCreationAvailable && handler.Last.State.Widgets.Single() == desktop.Widgets.Single(), "Light retains custom widget snapshot and creation capability");
}
handler.Reply = new(new("", []), 1, [new("bad", "set_wallpaper", "{\"path\":\"sample.png\",\"position\":\"fill\"}")]);
try { await pp.PlanAsync("编码", DesktopState.Initial, new(0, 0, 1200, 800), default); throw new Exception("Expected role rejection"); }
catch (InvalidDataException) { Check(rt.Calls == 0, "Pro rejects wrong-role tool before runtime invocation"); }
handler.Reply = new(new("", [new("set_clock_count", Count: 1)]), 1);
try { await pp.PlanAsync("编码", DesktopState.Initial, new(0, 0, 1200, 800), default); throw new Exception("Expected action rejection"); }
catch (InvalidDataException) { Check(true, "Pro rejects desktop action plans before controller execution"); }
foreach (var mode in new[] { AgentVariant.Light, AgentVariant.Pro })
{
    handler.Failure = new HttpRequestException("transport details", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused));
    try { await Planner(mode).PlanAsync("你好", DesktopState.Initial, new(0, 0, 1200, 800), default); throw new Exception("Expected refusal"); }
    catch (Exception error) when (error is HttpRequestException or InvalidOperationException)
    { Check(error is InvalidOperationException && error.Message == "请先登陆", mode + " refused connection uses login prompt"); }
    handler.Failure = new HttpRequestException("other network failure", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.HostNotFound));
    try { await Planner(mode).PlanAsync("你好", DesktopState.Initial, new(0, 0, 1200, 800), default); throw new Exception("Expected DNS failure"); }
    catch (HttpRequestException error) { Check(error.Message == "other network failure", mode + " other network errors retain original classification"); }
}
Console.WriteLine($"PASS {count} mode checks");

sealed class Handler : HttpMessageHandler
{
    public Exception? Failure;
    public GatewayRequest? Last;
    public GatewayReply Reply = new(new("答复", []), 1, TaskComplete: true);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        if (Failure is not null) throw Failure;
        Last = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options);
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(Reply, JsonData.Options)) };
    }
}
sealed class Runtime : INativeLocalToolRuntime
{
    public int Calls;
    public Task<LocalToolResult> ExecuteAsync(string request, LocalToolCall call, CancellationToken cancellation)
    { Calls++; return Task.FromResult(new LocalToolResult(call.Id, true, "fixture")); }
    public Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation) => Task.FromResult<IAsyncDisposable>(new Scope());
    private sealed class Scope : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
sealed class Wallpaper : IWallpaperAdapter
{
    public ImageInformation Inspect(string path) => throw new NotSupportedException();
    public ToolImage Preview(string path) => throw new NotSupportedException();
    public string Analyze(string path, string position) => throw new NotSupportedException();
    public Task<string> SetAsync(string path, string position, CancellationToken cancellation) => throw new NotSupportedException();
}
