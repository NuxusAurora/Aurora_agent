using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

var shellRiskOnly = args is ["--shell-risk", _];
var fullAccessOnly = args is ["--full-access", _];
var root = Path.GetFullPath(shellRiskOnly || fullAccessOnly ? args[1] : args.Single()); Directory.CreateDirectory(root);
var checks = new List<string>();
void Check(bool valid, string name) { if (!valid) throw new Exception(name); checks.Add(name); Console.WriteLine("PASS " + name); }
if (fullAccessOnly)
{
    await FullAccessChecks.Run(root, Check);
    File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }));
    Console.WriteLine($"{checks.Count} full-access checks passed.");
    return;
}
if (shellRiskOnly)
{
    await ShellRiskRegressionChecks.Run(root, Check);
    File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }));
    Console.WriteLine($"{checks.Count} shell-risk checks passed.");
    return;
}
LocalToolCall Call(string name, object arguments) => new(Guid.NewGuid().ToString("N"), name, JsonSerializer.Serialize(arguments,
    new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
var approvalCount = 0; var allow = true; ToolApproval? observedApproval = null;
using var runtime = new NativeToolRuntime(Path.Combine(root, "data"), (approval, cancellation) =>
{ cancellation.ThrowIfCancellationRequested(); approvalCount++; observedApproval = approval; return Task.FromResult(allow); });
async Task<LocalToolResult> Run(string name, object arguments) => await runtime.ExecuteAsync("在验收目录创建并检查文件", Call(name, arguments), default);
var write = await Run("write_file", new { path = "test.txt", content = "你好 Aurora\noriginal\n", overwrite = false });
Check(write.Success && File.ReadAllText(Path.Combine(runtime.Workspace, "test.txt")).Contains("你好"), "native UTF-8 creation writes and reads back without Codex");
Check(approvalCount == 0, "workspace operations do not request external permission");
var read = await Run("read_file", new { path = "test.txt", start_line = 2, max_lines = 1 });
using (var json = JsonDocument.Parse(read.Output)) Check(read.Success && json.RootElement.GetProperty("lines")[0].GetProperty("text").GetString() == "original", "read_file returns observed line with 1-based range");
Check(!(await Run("write_file", new { path = "test.txt", content = "destroy", overwrite = false })).Success && File.ReadAllText(Path.Combine(runtime.Workspace, "test.txt")).Contains("original"), "overwrite false preserves existing file");
Check((await Run("edit_file", new { path = "test.txt", old_text = "original", new_text = "verified" })).Success && File.ReadAllText(Path.Combine(runtime.Workspace, "test.txt")).Contains("verified"), "unique literal edit is atomically committed and verified");
Check(!(await Run("edit_file", new { path = "test.txt", old_text = "", new_text = "x" })).Success, "empty replacement rejected");
await Run("write_file", new { path = "duplicate.txt", content = "same same", overwrite = false });
Check(!(await Run("edit_file", new { path = "duplicate.txt", old_text = "same", new_text = "x" })).Success && File.ReadAllText(Path.Combine(runtime.Workspace, "duplicate.txt")) == "same same", "ambiguous edit preserves original file");
await Run("write_file", new { path = "blank.txt", content = new string('\n', 12000), overwrite = false });
Check((await Run("read_file", new { path = "blank.txt", max_lines = 500 })).Success, "read result budget includes line metadata");
await Run("write_file", new { path = "long.txt", content = new string('文', 12000), overwrite = false });
Check((await Run("read_file", new { path = "long.txt" })).Output.Length < 16384, "large Chinese line cannot exceed tool output contract");
Check(!(await Run("read_file", new { path = "test.txt", start_line = "wrong" })).Success, "wrong integer type fails before execution");
Check(!(await Run("read_file", new { path = "test.txt", unexpected = "field" })).Success, "unknown JSON arguments rejected");
Check(!(await Run("run_shell", new { script = "exit 0", working_directory = ".", timeout_seconds = 121 })).Success, "shell timeout bounded before approval");
var legacy = await runtime.ExecuteAsync("test", new("legacy", LocalTools.Name, "create a file"), default);
Check(!legacy.Success, "native runtime refuses legacy freeform model relay");
Check(!(await Run("read_file", new { path = Path.Combine(root, "data", "gateway.json") })).Success, "Aurora configuration directory is protected");
Check(!(await Run("read_file", new { path = "test.txt:secret" })).Success, "alternate stream paths rejected");
var external = Path.Combine(root, "external.txt"); File.WriteAllText(external, "external"); allow = false;
Check(!(await Run("write_file", new { path = external, content = "changed", overwrite = true })).Success && File.ReadAllText(external) == "external", "external write denial has no side effects");
Check(observedApproval!.UserRequest == "在验收目录创建并检查文件" && observedApproval.Details.Contains(external) && observedApproval.Tool == "write_file", "approval receives original user request and exact resolved operation");
using (var closed = new NativeToolRuntime(Path.Combine(root, "no-approval")))
Check(!(await closed.ExecuteAsync("读取验收文件", Call("read_file", new { path = external }), default)).Success, "missing approval callback denies external reads by default");
allow = true;
Check((await Run("read_file", new { path = external })).Success, "explicit per-call permission allows external read");
Directory.CreateDirectory(Path.Combine(runtime.Workspace, "nested")); File.WriteAllText(Path.Combine(runtime.Workspace, "nested", "find.txt"), "Aurora search marker");
Check((await Run("search_files", new { path = ".", query = "search marker" })).Output.Contains("find.txt"), "bounded literal search returns real file and line");
var link = Path.Combine(runtime.Workspace, "linked");
try
{
    Directory.CreateSymbolicLink(link, root);
    Check(!(await Run("read_file", new { path = "linked/external.txt" })).Success, "directory links cannot escape path policy");
    Check((await Run("list_files", new { path = ".", recursive = true })).Success, "recursive listing skips links without following them");
    Directory.Delete(link, false);
}
catch (UnauthorizedAccessException) { Console.WriteLine("SKIP symbolic link creation unavailable for current account"); }
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    try { await runtime.ExecuteAsync("test", Call("write_file", new { path = "cancelled.txt", content = "x", overwrite = false }), cancel.Token); Check(false, "cancel"); }
    catch (OperationCanceledException) { Check(!File.Exists(Path.Combine(runtime.Workspace, "cancelled.txt")), "cancelled call creates no file"); }
}
if (OperatingSystem.IsWindows())
{
    var shell = await Run("run_shell", new { script = "Write-Output '原生终端 verified'", working_directory = "." });
    using var json = JsonDocument.Parse(shell.Output);
    Check(shell.Success && json.RootElement.GetProperty("stdout").GetString()!.Contains("原生终端 verified"), "real Windows PowerShell returns Chinese output with no CLI model");
    Check(!(await Run("run_shell", new { script = "Write-Output 'failure marker'; exit 7", working_directory = "." })).Success, "real nonzero exit cannot become successful tool result");
    var noisy = await Run("run_shell", new { script = "Write-Output ('x' * 100000)", working_directory = "." });
    Check(noisy.Success && noisy.Output.Length < 16384 && noisy.Output.Contains("true"), "shell drains long output with bounded explicit truncation");
    Check(!(await Run("run_shell", new { script = "Start-Sleep -Seconds 10", working_directory = ".", timeout_seconds = 1 })).Success, "shell timeout stops process instead of returning a plan");
    var childScript = "Start-Sleep -Seconds 60";
    var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(childScript));
    var childPid = Path.Combine(runtime.Workspace, "child.pid");
    var command = "$child = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList '-NoProfile','-EncodedCommand','" + encoded + "' -WindowStyle Hidden -PassThru; [IO.File]::WriteAllText('child.pid', [string]$child.Id); Start-Sleep -Seconds 60";
    using var cancelled = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var descendantRun = runtime.ExecuteAsync("只在验收目录测试取消进程树", Call("run_shell", new { script = command, working_directory = "." }), cancelled.Token);
    // Exercise cancellation of a running child even when PowerShell cold startup exceeds three seconds.
    for (var attempt = 0; attempt < 400 && !File.Exists(childPid) && !descendantRun.IsCompleted; attempt++) await Task.Delay(50);
    cancelled.Cancel();
    try { await descendantRun; Check(false, "cancel shell"); }
    catch (OperationCanceledException)
    {
        Check(File.Exists(childPid), "cancel fixture actually started a descendant");
        var pid = int.Parse(File.ReadAllText(childPid)); await Task.Delay(200);
        bool exited; try { using var process = Process.GetProcessById(pid); exited = process.HasExited; } catch (ArgumentException) { exited = true; }
        Check(exited, "cancellation kills real descendant via Windows job object");
    }
    File.Delete(childPid);
    await Run("run_shell", new { script = command.Replace("Start-Sleep -Seconds 60", "exit 0"), working_directory = "." });
    var normalPid = int.Parse(File.ReadAllText(childPid)); await Task.Delay(200);
    bool normalExited; try { using var process = Process.GetProcessById(normalPid); normalExited = process.HasExited; } catch (ArgumentException) { normalExited = true; }
    Check(normalExited, "normal parent completion does not leak background children");
}
using (var web = new NativeToolRuntime(Path.Combine(root, "web"), (_, _) => Task.FromResult(true), webHandler: new WebFixture()))
{
    var page = await web.ExecuteAsync("读取example.com网页", Call("fetch_url", new { url = "https://example.com/" }), default);
    using var json = JsonDocument.Parse(page.Output);
    Check(page.Success && json.RootElement.GetProperty("text").GetString() == "Observed & verified", "web adapter extracts bounded text and drops active content");
    Check(!(await web.ExecuteAsync("test", Call("fetch_url", new { url = "http://127.0.0.1/" }), default)).Success, "web tool rejects local services");
    Check(!(await web.ExecuteAsync("test", Call("fetch_url", new { url = "http://user:password@example.com/" }), default)).Success, "web tool rejects URL credentials");
    Check(!(await web.ExecuteAsync("test", Call("fetch_url", new { url = "http://10.0.0.1/" }), default)).Success, "web tool rejects private resolved address");
}
Check(!Directory.EnumerateFiles(runtime.Workspace, ".aurora-*.tmp", SearchOption.AllDirectories).Any(), "file tool leaves no temporary commit artifacts");
await WallpaperChecks.Run(root, Check);
await OrganizationChecks.Run(root, Check);
await OneClickApprovalChecks.Run(root, Check);
await ToolActivityChecks.Run(root, Check);
await FullAccessChecks.Run(root, Check);
await ShellRiskRegressionChecks.Run(root, Check);
await ProjectWorkspaceChecks.Run(root, Check);
File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, codex_called = false }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"{checks.Count} native checks passed.");

sealed class WebFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    { Content = new StringContent("<style>hidden</style><script>doNotFollow()</script><h1>Observed &amp; verified</h1>", System.Text.Encoding.UTF8, "text/html") });
}
