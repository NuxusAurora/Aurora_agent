using System.Diagnostics;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

Console.InputEncoding = new System.Text.UTF8Encoding(false);
Console.OutputEncoding = new System.Text.UTF8Encoding(false);

if (args.FirstOrDefault() == "exec") { await FakeCliAsync(args); return; }
if (args.FirstOrDefault() == "delayed-child") { await Task.Delay(30_000); File.WriteAllText(args[1], "should never survive cancellation"); return; }
var root = Path.GetFullPath(args.LastOrDefault() ?? throw new ArgumentException("Pass an independent check directory."));
Directory.CreateDirectory(root);
if (args.FirstOrDefault() == "--real") { await RealAsync(root); return; }
if (args.FirstOrDefault() == "--brightness") { await BrightnessAsync(root); return; }
if (args.FirstOrDefault() == "--app-request") { await AppRequestAsync(root); return; }
if (args.FirstOrDefault() == "--tools-real") { await ToolsRealAsync(root); return; }
var checks = 0;
void Check(string name, Action run)
{
    try { run(); Console.WriteLine("PASS " + name); checks++; }
    catch (Exception error) { Console.Error.WriteLine("FAIL " + name + ": " + error.Message); Environment.ExitCode = 1; }
}
void Reject(string events)
{
    try { CodexPlanner.ValidateEvents(events); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Failed/incomplete agent turn was accepted.");
}
Check("Shell result is accepted in agent mode", () => CodexPlanner.ValidateEvents("""
    {"type":"turn.started"}
    {"type":"item.completed","item":{"type":"command_execution","status":"completed","exit_code":0,"aggregated_output":"verified"}}
    {"type":"turn.completed"}
    """));
Check("File editing and web search are accepted", () => CodexPlanner.ValidateEvents("""
    {"type":"turn.started"}
    {"type":"item.completed","item":{"type":"file_change","status":"completed","changes":[]}}
    {"type":"item.completed","item":{"type":"web_search","query":"official documentation"}}
    {"type":"turn.completed"}
    """));
Check("MCP, image and future tool events are accepted without an action whitelist", () => CodexPlanner.ValidateEvents("""
    {"type":"item.completed","item":{"type":"mcp_tool_call","status":"completed"}}
    {"type":"item.completed","item":{"type":"image_generation","status":"completed"}}
    {"type":"item.completed","item":{"type":"future_tool","status":"completed"}}
    {"type":"turn.completed"}
    """));
Check("A failed tool cannot dispatch a component plan", () => Reject("""
    {"type":"item.completed","item":{"type":"mcp_tool_call","status":"failed"}}
    {"type":"turn.completed"}
    """));
Check("Failed turn cannot dispatch a component plan", () => Reject("""
    {"type":"turn.failed","error":{"message":"approval denied"}}
    """));
Check("Incomplete turn cannot dispatch a component plan", () => Reject("""
    {"type":"turn.started"}
    """));
Check("Native permission preset is not overridden", () =>
{
    var start = CodexPlanner.CreateStartInfo("codex.exe", "workspace", "schema", "output");
    var arguments = start.ArgumentList.ToArray();
    var modelArgument = Array.IndexOf(arguments, "--model");
    if (modelArgument < 0 || modelArgument + 1 >= arguments.Length || arguments[modelArgument + 1] != "gpt-6-luna" || !arguments.Contains("model_reasoning_effort=\"low\""))
        throw new Exception("Requested GPT-6 Luna model or retained reasoning effort missing.");
    if (!arguments.Contains("--approve-for-me") || arguments.Contains("--ephemeral") || arguments.Any(x => x.Contains("approval_policy=") || x.Contains("danger-full-access") || x.Contains("bypass-approvals")))
        throw new Exception("Native automatic approval is disabled, overridden or widened.");
    if (!arguments.Contains("default_permissions=\":workspace\"") || arguments.Contains("--sandbox")) throw new Exception("Workspace profile missing or conflicting legacy sandbox flag supplied.");
    if (!arguments.Contains("shell_tool") || !arguments.Contains("code_mode_host") || !arguments.Contains("web_search=\"live\"")) throw new Exception("Execution runtime or search missing.");
    if (arguments.Contains("--ignore-user-config") || !arguments.Contains("notify=[]")) throw new Exception("Configured tools are hidden or notification hooks are inherited.");
    foreach (var feature in new[] { "plugins", "apps", "computer_use", "browser_use", "image_generation", "remote_plugin", "view_image", "unified_exec" })
        if (!arguments.Select((value, index) => index > 0 && value == feature && arguments[index - 1] == "--enable").Any(value => value))
            throw new Exception("Basic tool feature missing: " + feature);
    if (start.WorkingDirectory != "workspace" || !start.CreateNoWindow || start.UseShellExecute) throw new Exception("Workspace/process contract wrong.");
});
Check("Current desktop CLI takes precedence over legacy CLI", () =>
{
    var local = Path.Combine(root, "cli-selection");
    var legacy = Path.Combine(local, "Programs", "OpenAI", "Codex", "bin");
    var current = Path.Combine(local, "OpenAI", "Codex", "bin", "active-version");
    var ordinary = Path.Combine(local, "other-cli");
    foreach (var directory in new[] { legacy, current, ordinary })
    { Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "codex.exe"), "selection fixture"); }
    if (CodexPlanner.FindCli(string.Join(Path.PathSeparator, legacy, ordinary, current), local) != Path.Combine(current, "codex.exe"))
        throw new Exception("Legacy PATH entry shadowed the current desktop runtime.");
    if (CodexPlanner.FindCli(ordinary, local) != Path.Combine(ordinary, "codex.exe") || CodexPlanner.FindCli("", local) != Path.Combine(legacy, "codex.exe"))
        throw new Exception("PATH or legacy fallback changed unexpectedly.");
});
async Task CheckAsync(string name, Func<Task> run)
{
    try { await run(); Console.WriteLine("PASS " + name); checks++; }
    catch (Exception error) { Console.Error.WriteLine("FAIL " + name + ": " + error.Message); Environment.ExitCode = 1; }
}
var screen = new ScreenArea(0, 0, 1600, 1000);
var self = Environment.ProcessPath!;
await CheckAsync("Process tool result and local component plan coexist", async () =>
{
    var data = Path.Combine(root, "success");
    var planner = new CodexPlanner(data, cliPath: () => self);
    var plan = await planner.PlanAsync("agent-check:success", DesktopState.Initial, screen, default);
    if (plan.Actions is not [{ Kind: "set_cat_count", Count: 1 }]) throw new Exception("Component plan changed.");
    var workspace = Path.Combine(data, "agent-workspace");
    var observed = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(workspace, "arguments.json")))!;
    var modelArgument = Array.IndexOf(observed, "--model");
    if (modelArgument < 0 || modelArgument + 1 >= observed.Length || observed[modelArgument + 1] != "gpt-6-luna") throw new Exception("Requested model was not passed to the CLI process.");
    if (!observed.Contains("--approve-for-me") || !File.Exists(Path.Combine(workspace, "retained.txt"))) throw new Exception("Workspace artifact or permission missing.");
    if (Directory.EnumerateDirectories(Path.Combine(data, "ai-jobs")).Any()) throw new Exception("Request job leaked.");
});
foreach (var scenario in new[] { "failure", "invalid", "oversize" })
    await CheckAsync("Process " + scenario + " never returns a plan", async () =>
    {
        var data = Path.Combine(root, scenario);
        try { await new CodexPlanner(data, cliPath: () => self, requestTimeout: TimeSpan.FromSeconds(4)).PlanAsync("agent-check:" + scenario, DesktopState.Initial, screen, default); }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
        {
            if (Directory.EnumerateDirectories(Path.Combine(data, "ai-jobs")).Any()) throw new Exception("Failed job leaked.");
            return;
        }
        throw new Exception("Failed process was accepted or did not terminate promptly.");
    });
await CheckAsync("Cancellation kills the running process tree and cleans the job", async () =>
{
    var data = Path.Combine(root, "cancel");
    using var cancellation = new CancellationTokenSource();
    var pending = new CodexPlanner(data, cliPath: () => self).PlanAsync("agent-check:cancel", DesktopState.Initial, screen, cancellation.Token);
    var pidFile = Path.Combine(data, "agent-workspace", "child.pid");
    var deadline = Stopwatch.StartNew();
    while (!File.Exists(pidFile) && deadline.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(50);
    if (!File.Exists(pidFile)) throw new Exception("Fake process never started child.");
    var pid = int.Parse(File.ReadAllText(pidFile));
    cancellation.Cancel();
    try { await pending; throw new Exception("Cancelled process returned a plan."); } catch (OperationCanceledException) { }
    try { using var child = Process.GetProcessById(pid); if (!child.HasExited) throw new Exception("Child process survived."); } catch (ArgumentException) { }
    if (Directory.EnumerateDirectories(Path.Combine(data, "ai-jobs")).Any()) throw new Exception("Cancelled job leaked.");
});
await CheckAsync("Timeout reports that completed system changes may remain", async () =>
{
    var data = Path.Combine(root, "timeout");
    try { await new CodexPlanner(data, cliPath: () => self, requestTimeout: TimeSpan.FromMilliseconds(600)).PlanAsync("agent-check:wait", DesktopState.Initial, screen, default); }
    catch (TimeoutException error)
    {
        if (!error.Message.Contains("已完成的系统操作可能保留") || Directory.EnumerateDirectories(Path.Combine(data, "ai-jobs")).Any()) throw new Exception("Timeout semantics or cleanup wrong.");
        return;
    }
    throw new Exception("Timeout returned a plan.");
});
await CheckAsync("Shared API runtime scopes suggested instructions and cleans isolated data", async () =>
{
    var data = Path.Combine(root, "shared-runtime");
    var call = new LocalToolCall("tool_check", LocalTools.Name, "agent-check:shared-tool");
    var result = await new CodexLocalTools(data, () => self).ExecuteAsync("只查询验收文件", call, default);
    if (!result.Success || result.Id != call.Id || result.Output != "verified scoped tool output" ||
        !File.Exists(Path.Combine(data, "agent-workspace", "retained.txt")) || Directory.EnumerateDirectories(Path.Combine(data, "tool-jobs")).Any())
        throw new Exception("Shared runtime output or cleanup failed: " + JsonSerializer.Serialize(result, JsonData.Options));
});
Console.WriteLine($"{checks} checks passed.");

static async Task FakeCliAsync(string[] arguments)
{
    var prompt = await Console.In.ReadToEndAsync();
    File.WriteAllText("arguments.json", JsonSerializer.Serialize(arguments));
    var output = arguments[Array.IndexOf(arguments, "-o") + 1];
    Console.WriteLine("{\"type\":\"turn.started\"}");
    Console.Out.Flush();
    if (prompt.Contains("agent-check:wait")) { await Task.Delay(30_000); return; }
    if (prompt.Contains("agent-check:cancel"))
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("delayed-child"); start.ArgumentList.Add(Path.GetFullPath("survived.txt"));
        using var child = Process.Start(start)!;
        File.WriteAllText("child.pid", child.Id.ToString());
        await Task.Delay(30_000); return;
    }
    if (prompt.Contains("agent-check:oversize")) { Console.Write(new string('x', 4_300_000)); Console.Out.Flush(); await Task.Delay(30_000); return; }
    var kind = prompt.Contains("agent-check:invalid") ? "arbitrary_shell" : "set_cat_count";
    if (prompt.Contains("agent-check:shared-tool"))
    {
        if (!prompt.Contains("真实用户本次原话") || !prompt.Contains("只能在真实用户本次原话")) throw new Exception("Tool suggestion lost its scope boundary.");
        File.WriteAllText("retained.txt", "persistent shared tool artifact");
        File.WriteAllText(output, JsonSerializer.Serialize(new ActionPlan("verified scoped tool output", []), JsonData.Options));
        Console.WriteLine("{\"type\":\"item.completed\",\"item\":{\"type\":\"mcp_tool_call\",\"status\":\"completed\"}}");
        Console.WriteLine("{\"type\":\"turn.completed\"}"); return;
    }
    File.WriteAllText(output, JsonSerializer.Serialize(new ActionPlan("", [new(kind, Count: 1)]), JsonData.Options));
    if (prompt.Contains("agent-check:failure")) { Console.WriteLine("{\"type\":\"turn.failed\",\"error\":{\"message\":\"automatic approval rejected\"}}"); return; }
    File.WriteAllText("retained.txt", "persistent workspace");
    Console.WriteLine("{\"type\":\"item.completed\",\"item\":{\"type\":\"command_execution\",\"status\":\"completed\",\"exit_code\":0}}");
    Console.WriteLine("{\"type\":\"turn.completed\"}");
}

static async Task RealAsync(string directory)
{
    var planner = new CodexPlanner(directory);
    var plan = await planner.PlanAsync("只查询当前屏幕实际亮度是多少，不改变亮度、不调用其他应用、不修改文件。请使用系统工具查询并返回数值。", DesktopState.Initial, new ScreenArea(0, 0, 1600, 1000), default);
    if (plan.Actions.Length != 0 || string.IsNullOrWhiteSpace(plan.Reply)) throw new Exception("Brightness query did not return an answer.");
    File.WriteAllText(Path.Combine(directory, "brightness-query.json"), JsonSerializer.Serialize(plan, JsonData.Options));
    Console.WriteLine(JsonSerializer.Serialize(plan, JsonData.Options));
    var local = await planner.PlanAsync("显示一只小猫，只使用本地组件动作，不要调用Shell工具，不要修改其他任何内容。", DesktopState.Initial, new ScreenArea(0, 0, 1600, 1000), default);
    if (local.Actions is not [{ Kind: "set_cat_count", Count: 1 }]) throw new Exception("Existing component plan was not preserved.");
    File.WriteAllText(Path.Combine(directory, "component-plan.json"), JsonSerializer.Serialize(local, JsonData.Options));
    Console.WriteLine("PASS real brightness query and component plan");
}

static async Task ToolsRealAsync(string directory)
{
    var workspace = Path.Combine(directory, "agent-workspace");
    var request = "在本次独立工作区创建tool-check.txt，内容为aurora-shared-tools，然后用文件补丁改为aurora-shared-tools-verified并读回。使用实际提供的cua_repl工具执行一次await cua.getState()查询浏览器连接，不点击页面、不发消息、不改系统；该工具可能直接提供或在functions的工具元数据里，先核对。请返回真实工具名字和查询结果；actions=[]，reply不可为空。";
    var result = await new CodexLocalTools(directory).ExecuteAsync(request, new("real_tools", LocalTools.Name, request), default);
    File.WriteAllText(Path.Combine(directory, "tools-real.json"), JsonSerializer.Serialize(result, JsonData.Options));
    var file = Path.Combine(workspace, "tool-check.txt");
    if (!result.Success || string.IsNullOrWhiteSpace(result.Output) || !File.Exists(file) || File.ReadAllText(file).Trim() != "aurora-shared-tools-verified")
        throw new Exception("Real shared tools or retained file verification failed: " + result.Output);
    Console.WriteLine(JsonSerializer.Serialize(result, JsonData.Options));
}

static async Task AppRequestAsync(string directory)
{
    var history = new PlannerConversation(directory);
    history.Remember("打开网易云音乐", new("", [new("open_app", App: "cloudmusic")]));
    history.RecordOutcome("打开网易云音乐", "没有在已接入的安装位置找到 网易云音乐；后续可增加自定义软件路径。");
    var request = "你在我的电脑上查找网易云，然后自己接入";
    history.Remember(request, new("我不能自行接入软件或扩展 Aurora 的程序与配置；当前支持的操作只能打开已安装的网易云音乐。", []));
    var plan = await new CodexPlanner(directory).PlanAsync(request, DesktopState.Initial, new ScreenArea(0, 0, 1600, 1000), default);
    File.WriteAllText(Path.Combine(directory, "app-request.json"), JsonSerializer.Serialize(plan, JsonData.Options));
    if (plan.Actions is not [{ Kind: "open_app", App: "cloudmusic" }] || plan.Reply != "")
        throw new Exception("Software discovery request was refused or claimed complete before execution: " + JsonSerializer.Serialize(plan, JsonData.Options));
    Console.WriteLine("PASS real AI plans CloudMusic discovery despite the previous failed lookup and refusal; execution remains with the local executor.");
}

static async Task BrightnessAsync(string directory)
{
    var before = int.Parse((await PowerShellAsync("Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness | Where-Object Active | Select-Object -ExpandProperty CurrentBrightness")).Trim());
    var target = before < 100 ? before + 1 : 99;
    var readback = -1;
    var restored = -1;
    ActionPlan? plan = null;
    try
    {
        plan = await new CodexPlanner(directory).PlanAsync($"将当前屏幕亮度调到{target}%，使用系统工具实际执行并读回验证。不要更改其他设置或组件，成功后reply留空。", DesktopState.Initial, new ScreenArea(0, 0, 1600, 1000), default);
        readback = int.Parse((await PowerShellAsync("Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness | Where-Object Active | Select-Object -ExpandProperty CurrentBrightness")).Trim());
        if (plan.Actions.Length != 0 || plan.Reply != "" || readback != target) throw new Exception("Actual brightness did not match request: " + JsonSerializer.Serialize(plan, JsonData.Options) + "; readback=" + readback);
    }
    finally
    {
        await PowerShellAsync($"Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods | Where-Object Active | Invoke-CimMethod -MethodName WmiSetBrightness -Arguments @{{Timeout=[uint32]1;Brightness=[byte]{before}}} | Out-Null");
        restored = int.Parse((await PowerShellAsync("Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness | Where-Object Active | Select-Object -ExpandProperty CurrentBrightness")).Trim());
        File.WriteAllText(Path.Combine(directory, "brightness-write.json"), JsonSerializer.Serialize(new { before, target, readback, restored, restored_original = restored == before, plan }, JsonData.Options));
        if (restored != before) throw new Exception("Brightness restore failed; actual=" + restored + ", original=" + before);
    }
    Console.WriteLine($"PASS real agent brightness {before}->{readback}, restored {restored}");
}

static async Task<string> PowerShellAsync(string command)
{
    var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-Command"); start.ArgumentList.Add("$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; " + command);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new Exception(await error);
    return await output;
}
