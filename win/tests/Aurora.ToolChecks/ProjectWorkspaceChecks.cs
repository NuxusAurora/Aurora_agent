using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class ProjectWorkspaceChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var data = Path.Combine(root, "project-metadata"); var alpha = Path.Combine(root, "project-alpha"); var beta = Path.Combine(root, "project-beta");
        ToolApproval? observed = null;
        using var shared = new SemaphoreSlim(1);
        using var a = new NativeToolRuntime(Path.Combine(data, "a"), (approval, _) => { observed = approval; return Task.FromResult(false); },
            protectedRoots: [data], workspaceRoot: alpha, approvalContext: "conversation-alpha", executionGate: shared);
        using var b = new NativeToolRuntime(Path.Combine(data, "b"), protectedRoots: [data], workspaceRoot: beta, executionGate: shared);
        LocalToolCall Write(string path, string content) => new(Guid.NewGuid().ToString("N"), "write_file", JsonSerializer.Serialize(new { path, content, overwrite = false }));
        var results = await Task.WhenAll(a.ExecuteAsync("写 Alpha 文件", Write("same.py", "alpha"), default), b.ExecuteAsync("写 Beta 文件", Write("same.py", "beta"), default));
        check(results.All(result => result.Success) && File.ReadAllText(Path.Combine(alpha, "same.py")) == "alpha" && File.ReadAllText(Path.Combine(beta, "same.py")) == "beta",
            "explicit projects resolve the same relative filename independently without changing process cwd");
        check(observed is null, "project-local file operations retain existing workspace permission policy");
        var outside = Path.Combine(root, "not-a-project-file.txt");
        var denied = await a.ExecuteAsync("原话不包含项目元数据", Write(outside, "denied"), default);
        check(!denied.Success && !File.Exists(outside) && observed?.Context == "conversation-alpha" && observed.UserRequest == "原话不包含项目元数据",
            "external file denial preserves original request and carries separate conversation approval identity");
        var protectedFile = new LocalToolCall("protected", "read_file", JsonSerializer.Serialize(new { path = Path.Combine(data, "secret.json") }));
        observed = null; var secret = await a.ExecuteAsync("读取配置", protectedFile, default);
        check(!secret.Success && observed is null, "project directory override cannot bypass protected application metadata");
        foreach (var forbidden in new[] { data, Path.Combine(data, "child"), root, Path.GetPathRoot(root)! })
        {
            var refused = false;
            try { NativeToolRuntime.ValidateProjectWorkspace(forbidden, [data]); }
            catch (Exception error) when (error is UnauthorizedAccessException or ArgumentException) { refused = true; }
            check(refused, "project root refuses protected overlap or whole disk: " + Path.GetFileName(forbidden));
        }
        await shared.WaitAsync();
        using (var cancellation = new CancellationTokenSource())
        {
            var pending = b.ExecuteAsync("取消排队中的调用", Write("cancelled.py", "never"), cancellation.Token); cancellation.Cancel();
            try { await pending; throw new Exception("Queued operation was not cancelled."); }
            catch (OperationCanceledException) { check(!File.Exists(Path.Combine(beta, "cancelled.py")), "cancelling a shared execution wait creates no file and leaves other sessions intact"); }
        }
        shared.Release();
        var work = new Aurora.Work.WorkWorkspace(Path.Combine(data, "work"), alpha);
        check(work.WorkspaceRoot == a.Workspace, "work artifacts and native file tools use the identical real project root");
        work.Bind(Guid.NewGuid().ToString("N"), "核对项目成果");
        work.Define(Aurora.Work.OfficeJson.Write(new Aurora.Work.WorkDefinition("报告", ["制作"], [new("报告", "docx", ["fixture"])])));
        work.Produce("报告", "fixture.docx", Aurora.Work.OfficeJson.Write(new Aurora.Work.OfficeSpec("fixture", Blocks: [new("paragraph", "fixture")])), null, default);
        using var export = new NativeToolRuntime(Path.Combine(data, "work"), (approval, _) => { observed = approval; return Task.FromResult(false); },
            protectedRoots: [data], workspaceRoot: alpha, work: work, approvalContext: "conversation-export", executionGate: shared);
        var destination = Path.Combine(root, "export-denied.docx");
        try { await export.ExportFromWindowAsync(work.Snapshot!.Artifacts.Single().Id, destination, default); throw new Exception("Export denial ignored."); }
        catch (InvalidOperationException) { check(!File.Exists(destination) && observed?.Context == "conversation-export" && observed.UserRequest == "核对项目成果", "manual artifact export keeps conversation identity and denial creates no file"); }
    }
}
