using System.Text.Json;
using System.IO;
using ClearDesk.Core;
using ClearDesk.Desktop;

Console.InputEncoding = new System.Text.UTF8Encoding(false);
Console.OutputEncoding = new System.Text.UTF8Encoding(false);

if (args.FirstOrDefault() == "exec")
{
    var prompt = await Console.In.ReadToEndAsync();
    File.WriteAllText("prompt.txt", prompt);
    var current = JsonSerializer.Deserialize<string>(prompt[(prompt.LastIndexOf("用户原话（JSON字符串）：", StringComparison.Ordinal) + "用户原话（JSON字符串）：".Length)..].Trim())!;
    if (current == "repair-cancel") { await Task.Delay(30_000); return; }
    if (current == "repair-failure") { Console.WriteLine("{\"type\":\"turn.failed\",\"error\":{\"message\":\"injected failure\"}}"); return; }
    var output = args[Array.IndexOf(args, "-o") + 1];
    File.WriteAllText(output, JsonSerializer.Serialize(new ActionPlan("要隐藏哪些图标？", []), JsonData.Options));
    Console.WriteLine("{\"type\":\"turn.completed\"}");
    return;
}
var root = Path.GetFullPath(args.Last());
Directory.CreateDirectory(root);
var screen = new ScreenArea(0, 0, 1600, 1000);
var passed = 0;
async Task Check(string name, Func<Task> run)
{
    try { await run(); Console.WriteLine("PASS " + name); passed++; }
    catch (Exception error) { Console.Error.WriteLine("FAIL " + name + ": " + error.Message); Environment.ExitCode = 1; }
}
if (args.FirstOrDefault() == "--app-discovery")
{
    await AppDiscoveryChecks.RunAsync(root, Check);
    Console.WriteLine($"{passed} app discovery checks passed.");
    return;
}
if (args.FirstOrDefault() == "--app-discovery-native")
{
    AppDiscoveryChecks.Native(root);
    return;
}
if (args.FirstOrDefault() == "--native")
{
    await Check("Real Shell visibility changes, verifies and restores", () => VisibilityChecks.NativeAsync(root));
    Console.WriteLine($"{passed} native checks passed.");
    return;
}
if (args.FirstOrDefault() == "--real")
{
    await Check("Real AI and window retain context and verify desktop visibility", () => IntegrationChecks.RunAsync(root));
    Console.WriteLine($"{passed} integration checks passed.");
    return;
}
if (args.FirstOrDefault() == "--persistence")
{
    await PersistenceChecks.RunAsync(root, Check);
    Console.WriteLine($"{passed} persistence checks passed.");
    return;
}
if (args.FirstOrDefault() is "--restart-real-write" or "--restart-real-read")
{
    await Check("Real AI restores chat and context across processes", () => RestartIntegrationChecks.RunAsync(root, args[0].EndsWith("read", StringComparison.Ordinal)));
    Console.WriteLine($"{passed} restart integration checks passed.");
    return;
}
await Check("Follow-up receives previous request and clarification", async () =>
{
    var data = Path.Combine(root, "follow-up");
    var planner = new CodexPlanner(data, cliPath: () => Environment.ProcessPath!);
    await planner.PlanAsync("隐藏桌面图标 regression-first-request", DesktopState.Initial, screen, default);
    await planner.PlanAsync("右上角那些 regression-second-request", DesktopState.Initial, screen, default);
    var prompt = File.ReadAllText(Path.Combine(data, "agent-workspace", "prompt.txt"));
    // JSON escaped Chinese is decoded by parsing the history in later checks.
    if (!prompt.Contains("regression-first-request") || !prompt.Contains("regression-second-request"))
        throw new Exception("Previous request disappeared from the next AI prompt.");
});
await Check("Icon visibility is a validated external boolean action", () =>
{
    var action = new DesktopAction("set_icons_visible", Enabled: false);
    var before = DesktopState.Initial;
    var after = Actions.ValidateAndProject(before, new("", [action]), screen);
    if (!Actions.IsExternal(action) || after.Revision != before.Revision || !after.Widgets.SequenceEqual(before.Widgets)) throw new Exception("Visibility must not mutate component state.");
    return Task.CompletedTask;
});
await MemoryChecks.RunAsync(root, Check);
await VisibilityChecks.RunAsync(root, Check);
Console.WriteLine($"{passed} repair checks passed.");
