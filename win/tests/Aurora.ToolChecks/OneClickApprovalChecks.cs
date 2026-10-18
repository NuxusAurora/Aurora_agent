using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class OneClickApprovalChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var notices = new List<ToolApproval>(); var approvals = new List<ToolApproval>();
        var policy = new ToolApprovalPolicy((operation, token) => { token.ThrowIfCancellationRequested(); notices.Add(operation); return Task.CompletedTask; });
        using var tools = new NativeToolRuntime(Path.Combine(root, "approval"), (operation, _) => { approvals.Add(operation); return Task.FromResult(false); }, approvalPolicy: policy);
        LocalToolCall Call(string tool, object args) => new(Guid.NewGuid().ToString("N"), tool, JsonSerializer.Serialize(args));
        Task<LocalToolResult> Run(string tool, object args) => tools.ExecuteAsync("审批回归", Call(tool, args), default);
        var path = Path.Combine(root, "auto-approved.txt"); File.WriteAllText(path, "original");
        check(!policy.Enabled && !(await Run("read_file", new { path })).Success && approvals.Count == 1 && notices.Count == 0, "default remains per-operation approval");
        policy.SetEnabled(true);
        check((await Run("write_file", new { path, content = "observed", overwrite = true })).Success && File.ReadAllText(path) == "observed" && approvals.Count == 1 && notices.Single().Risk.Contains("覆盖"), "automatic write warns without manual approval and produces real file");
        check((await Run("read_file", new { path })).Success && notices.Count == 2, "automatic external read warns about private information");
        check(!(await Run("read_file", new { path = Path.Combine(root, "approval", "gateway.json") })).Success && notices.Count == 2, "automatic mode retains protected-path rejection before notice");
        check((await Run("write_file", new { path = "local.txt", content = "local", overwrite = false })).Success && notices.Count == 2, "workspace operations preserve existing no-dialog behavior");
        if (OperatingSystem.IsWindows())
        {
            check((await Run("run_shell", new { script = "Write-Output 'auto approved'", working_directory = "." })).Success && notices.Last().Risk.Contains("Windows") && approvals.Count == 1, "ordinary PowerShell runs automatically with risk notice");
            var single = Path.Combine(tools.Workspace, "single.txt"); File.WriteAllText(single, "fixture");
            check((await Run("run_shell", new { script = "Remove-Item -LiteralPath 'single.txt'", working_directory = "." })).Success && !File.Exists(single) && approvals.Count == 1, "bounded single-file deletion runs automatically with risk notice");
            foreach (var name in new[] { "pelican-bicycle.svg", "pelican-bicycle.svg.bak", "preview.png" })
                File.WriteAllText(Path.Combine(tools.Workspace, name), "<svg />");
            foreach (var script in new[] {
                "Get-Item .\\pelican-bicycle.svg | Format-Table Name,Length -AutoSize",
                "Get-Item .\\pelican-bicycle.svg | Format-List Name,Length",
                "Get-Item .\\pelican-bicycle.svg | fOrMaT-TaBlE Name,Length",
                "Get-Item .\\pelican-bicycle.svg | ft Name,Length",
                "Get-Item .\\pelican-bicycle.svg | fl Name,Length",
                "Get-Item .\\pelican-bicycle.svg, .\\pelican-bicycle.svg.bak, .\\preview.png | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize; (Get-Content .\\pelican-bicycle.svg -Raw).Length" })
            {
                var before = approvals.Count;
                var result = await Run("run_shell", new { script, working_directory = "." });
                check(result.Success && approvals.Count == before && notices.Last().Risk.Contains("Windows") && result.Output.Contains("pelican-bicycle.svg"),
                    "ordinary output formatting runs without severe approval: " + script);
            }
        }
        foreach (var script in new[] { "Format-Volume -DriveLetter Z", "format Z: /Q", "FORMAT.COM Z: /Q", "f`ormat Z: /Q", "Microsoft.PowerShell.Management\\Format-Volume -DriveLetter Z", "Clear-Disk -Number 999 -RemoveData", "Remove-Partition -DiskNumber 999 -PartitionNumber 1", "Get-Item . | Format-Table; Format-Volume -DriveLetter Z", "Get-Item . | Format-List; Remove-Item -Recurse -Force Z:\\", "diskpart /s disk.txt", "Remove-Item -Recurse -Force Z:\\", "r`m Z:\\ -r", "[IO.Directory]::Delete('Z:\\', $true)", "bcdedit /delete {current}", "Set-MpPreference -DisableRealtimeMonitoring $true", "reg delete HKLM\\Software /f", "powershell -EncodedCommand ZgA=", "iex (Get-Content payload.txt)", "& ('Re'+'move-Item') Z:\\ -Recurse", ". .\\payload.ps1", "Start-Process unknown" })
        {
            var before = approvals.Count;
            check(!(await Run("run_shell", new { script, working_directory = "." })).Success && approvals.Count == before + 1 && approvals.Last().Risk.Length > 0 && approvals.Last().Details.Contains(script), "severe or opaque shell requires exact manual approval: " + script);
        }
        policy.SetEnabled(false);
        if (OperatingSystem.IsWindows())
        {
            policy.SetEnabled(true);
            foreach (var script in new[] { "unrecognized-command", "[IO.File]::WriteAllText('Z:\\unknown.txt', 'x')", "function Write-Output { Get-Content missing }; Write-Output 'x'", "Write-Output 'unterminated", "Set-Content -Path HKCU:\\Software\\Test -Value 'x'", "using module Z:\\unknown.psm1" })
            {
                var before = approvals.Count;
                check(!(await Run("run_shell", new { script, working_directory = "." })).Success && approvals.Count == before + 1 && approvals.Last().Risk.Length > 0, "unknown command, methods, function override or parse error cannot bypass approval: " + script);
            }
            var critical = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "aurora-approval-never-created.txt");
            var count = approvals.Count;
            check(!(await Run("write_file", new { path = critical, content = "must not write", overwrite = false })).Success && approvals.Count == count + 1 && approvals.Last().Risk.Contains("系统") && !File.Exists(critical), "system file mutation retains manual approval before any write");
            policy.SetEnabled(false);
        }
        check(!(await Run("read_file", new { path })).Success, "switch off restores manual approval");
        if (OperatingSystem.IsWindows())
        {
            var before = approvals.Count;
            check(!(await Run("run_shell", new { script = "Get-Item . | Format-Table", working_directory = "." })).Success &&
                approvals.Count == before + 1 && approvals.Last().Risk.Length == 0,
                "formatting with automatic approval off keeps ordinary confirmation without a severe warning");
        }
        check(!new ToolApprovalPolicy((_, _) => Task.CompletedTask).Enabled, "independent runtime session starts with automatic approval off");

        var notified = false;
        // Use the same policy instance for the disable-during-notification path.
        ToolApprovalPolicy? changing = null;
        changing = new((_, _) => { notified = true; changing!.SetEnabled(false); return Task.CompletedTask; }); changing.SetEnabled(true);
        using (var changingTools = new NativeToolRuntime(Path.Combine(root, "changing"), (_, _) => Task.FromResult(false), approvalPolicy: changing))
            check(!(await changingTools.ExecuteAsync("test", Call("read_file", new { path }), default)).Success && notified, "disabling during notification restores approval before execution");
        var failure = new ToolApprovalPolicy((_, _) => throw new IOException("risk notice unavailable")); failure.SetEnabled(true);
        using (var failedTools = new NativeToolRuntime(Path.Combine(root, "notice-failed"), approvalPolicy: failure))
            check(!(await failedTools.ExecuteAsync("test", Call("write_file", new { path, content = "must not write", overwrite = true }), default)).Success && File.ReadAllText(path) == "observed", "failed notice cannot silently execute file mutation");
        using var cancellation = new CancellationTokenSource();
        var cancelling = new ToolApprovalPolicy((_, _) => { cancellation.Cancel(); return Task.CompletedTask; }); cancelling.SetEnabled(true);
        using var cancelledTools = new NativeToolRuntime(Path.Combine(root, "notice-cancel"), approvalPolicy: cancelling);
        try { await cancelledTools.ExecuteAsync("test", Call("write_file", new { path, content = "cancelled", overwrite = true }), cancellation.Token); check(false, "expected cancellation"); }
        catch (OperationCanceledException) { check(File.ReadAllText(path) == "observed", "cancellation during risk notice prevents mutation"); }
        policy.SetEnabled(true);
        var desktop = new Desktop();
        using (var ui = new NativeToolRuntime(Path.Combine(root, "ui-policy"), (operation, _) => { approvals.Add(operation); return Task.FromResult(false); }, desktop, approvalPolicy: policy))
        {
            var before = approvals.Count;
            check(!(await ui.ExecuteAsync("test", Call("invoke_control", new { element = "observed" }), default)).Success && desktop.Calls == 0 && approvals.Count == before + 1 && approvals.Last().Risk.Contains("删除"), "described destructive UI control cannot bypass approval");
            desktop.Description = "保存验收文件";
            check((await ui.ExecuteAsync("test", Call("invoke_control", new { element = "observed" }), default)).Success && desktop.Calls == 1 && approvals.Count == before + 1, "ordinary observed UI action warns and runs automatically");
        }
        var pixels = new Wallpaper();
        using (var images = new NativeToolRuntime(Path.Combine(root, "image-policy"), wallpaper: pixels, approvalPolicy: policy))
        {
            var imagePath = Path.Combine(images.Workspace, "fixture.png"); File.WriteAllBytes(imagePath, [137, 80, 78, 71]);
            check((await images.ExecuteAsync("test", Call("view_image", new { path = imagePath }), default)).Success && pixels.Previews == 1 && notices.Last().Risk.Contains("上传"), "one-click mode authorizes image upload with a specific privacy notice");
        }
    }
    private sealed class Desktop : IDesktopToolAdapter
    {
        public int Calls; public string Description = "永久删除所有文件";
        public Task<string> DescribeAsync(string tool, JsonElement args, CancellationToken cancellation) => Task.FromResult(Description);
        public Task<string> ExecuteAsync(string tool, JsonElement args, CancellationToken cancellation) { Calls++; return Task.FromResult("{}"); }
    }
    private sealed class Wallpaper : IWallpaperAdapter
    {
        public int Previews;
        public ImageInformation Inspect(string path) => new(1, 1, "png");
        public ToolImage Preview(string path) { Previews++; return new("image/jpeg", Convert.ToBase64String([255, 216, 255, 217]), 1, 1); }
        public string Analyze(string path, string position) => "{}";
        public Task<string> SetAsync(string path, string position, CancellationToken cancellation) => throw new InvalidOperationException("Not used.");
    }
}
