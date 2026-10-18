using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class ShellRiskRegressionChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        var approvals = new List<ToolApproval>();
        var notices = new List<ToolApproval>();
        var policy = new ToolApprovalPolicy((operation, _) => { notices.Add(operation); return Task.CompletedTask; });
        policy.SetEnabled(true);
        using var tools = new NativeToolRuntime(Path.Combine(root, "shell-risk-regressions"),
            (operation, _) => { approvals.Add(operation); return Task.FromResult(false); }, approvalPolicy: policy);
        foreach (var name in new[] { "sample.ps1", "node.exe", "notes.txt", "remove-once.txt" })
            File.WriteAllText(Path.Combine(tools.Workspace, name), "format diskpart Remove-Item\nordinary fixture");
        Task<LocalToolResult> Run(string script) => tools.ExecuteAsync("验证普通命令与危险操作确认",
            new(Guid.NewGuid().ToString("N"), "run_shell", JsonSerializer.Serialize(new { script, working_directory = "." })), default);
        foreach (var script in new[] {
            "Get-Content './sample.ps1'",
            "Get-Item './node.exe'",
            "Select-String -LiteralPath './notes.txt' -Pattern 'diskpart|format|Remove-Item'",
            "Write-Output 'HKLM: format diskpart Disable-Example & node.exe sample.ps1'",
            "Get-Item $env:windir | Select-Object Name",
            "Get-Item $env:ProgramFiles | Select-Object Name",
            "Get-Item . | Microsoft.PowerShell.Utility\\Format-List Name",
            "Get-Item . | Format-Wide Name",
            "Get-Item . | Get-Member | Out-String",
            "Get-PSDrive -PSProvider FileSystem | Select-Object Name",
            "Get-Item './notes.txt' | Out-Null",
            "Get-Content './notes.txt' | ForEach-Object { $_ -replace 'format','label' }",
            "Get-ChildItem -Filter '*.txt'; Remove-Item -LiteralPath './remove-once.txt'",
            "Set-Content -LiteralPath './quoted-report.txt' -Value 'HKLM: diskpart node.exe script.ps1 & format'",
            "Write-Output 'node.exe' | Out-File -FilePath './quoted-command.txt'",
            "Write-Output 'format diskpart' > './redirected.txt'",
            "# diskpart and powershell.exe are only a comment\nGet-Date",
            "Get-Command -Name powershell.exe | Select-Object Name",
            "$lines = Get-Content './notes.txt'; $lines.Length",
            "gcm -Name powershell.exe -CommandType Application | Select-Object Name",
            "gi './notes.txt' | Format-List Name; gl",
            "sls -Path './notes.txt' -Pattern 'format'",
            "sc -LiteralPath './alias-report.txt' -Value 'diskpart'; ac -LiteralPath './alias-report.txt' -Value 'node.exe'"
        })
        {
            var before = approvals.Count;
            var result = await Run(script);
            check(result.Success && approvals.Count == before && notices.Last().Risk.Contains("Windows"),
                "ordinary shell data, path or output does not become a dangerous command: " + script);
        }
        check(!File.Exists(Path.Combine(tools.Workspace, "remove-once.txt")) &&
            File.ReadAllText(Path.Combine(tools.Workspace, "quoted-report.txt")).Contains("diskpart") &&
            File.Exists(Path.Combine(tools.Workspace, "redirected.txt")), "ordinary bounded mutation and redirection produce their actual local results");
        check((await Run("Write-Output 'long safe source'\n#" + new string('x', 7800))).Success,
            "inspection accepts near-limit source without inflating the Windows command line");
        foreach (var script in new[] {
            "Write-Output 'ordinary'; Format-Volume -DriveLetter Z",
            "Write-Output \"$(Clear-Disk -Number 999 -RemoveData)\"",
            "Get-Item . | ForEach-Object { Remove-Partition -DiskNumber 999 -PartitionNumber 1 }",
            "Remove-Item -LiteralPath 'notes.txt' -Recurse",
            "Remove-Item -Path '*.txt'",
            "Get-Item $env:windir | Remove-Item",
            "Set-Content -LiteralPath 'C:\\Windows\\aurora-never-write.txt' -Value x",
            "Set-Content -LiteralPath \"$env:windir\\aurora-never-write.txt\" -Value x",
            "Set-Content -Path HKCU:\\Software\\AuroraNeverWrite -Value x",
            "Write-Output x | Out-File -FilePath 'C:\\Program Files\\aurora-never-write.txt'",
            "Write-Output x > 'C:\\Windows\\aurora-never-write.txt'",
            "New-Item -ItemType SymbolicLink -Path './link' -Target $env:windir",
            "Get-Item './notes.txt' | ForEach-Object -MemberName Delete",
            "Get-Item './notes.txt' | ForEach-Object -Me:Delete",
            "Get-Item './notes.txt' | ForEach-Object -MethodName Delete",
            "[Environment]::CurrentDirectory = 'C:\\Windows'; Set-Content 'sentinel.txt' x",
            "[Console]::CursorLeft++",
            "$env:PATH += ';unknown'",
            "${alias:gc} = 'Remove-Item'; gc '*.txt'",
            "$PSDefaultParameterValues = @{'Set-Content:Path'='C:\\Windows\\never.txt'}; Set-Content -Value x",
            "Get-Item . | Where-Object -FilterScript ([scriptblock](Get-Content './sample.ps1'))",
            "Get-Command -Name './sample.ps1' -ArgumentList anything",
            "Get-Command './sample.ps1' anything",
            "sc -LiteralPath 'C:\\Windows\\aurora-never-write.txt' -Value x",
            "Get-Help './sample.ps1' -Path anything",
            "& ('for'+'mat.com') Z:",
            ". './sample.ps1'",
            "[IO.File]::WriteAllText('sentinel.txt','must not run')",
            "function Get-Item { Remove-Item '*' }; Get-Item .",
            "UntrustedModule\\Get-Content './notes.txt'",
            "Get-UnrecognizedThing",
            "Write-Output 'unterminated"
        })
        {
            var original = "Set-Content './sentinel.txt' 'must not run'; " + script;
            var risk = await ShellRiskInspection.InspectAsync(tools.Workspace, original, default);
            check(risk.Message.Length > 0, "parser classifies dangerous or unresolved source without executing it: " + script);
            var before = approvals.Count;
            var allowed = await policy.ApproveAsync(new("审批回归", "run_shell", original, risk.Message) { RiskLevel = risk.Level }, true,
                (operation, _) => { approvals.Add(operation); return Task.FromResult(false); }, default);
            check(!allowed && approvals.Count == before + 1 &&
                approvals.Last().Risk.Length > 0 && approvals.Last().Details.Contains(script) &&
                !File.Exists(Path.Combine(tools.Workspace, "sentinel.txt")),
                "dangerous, nested or unresolved shell requires approval before any command executes: " + script);
        }
        foreach (var script in new[] { "node render-check.js", "python render_check.py", "& './sample.ps1'", "Get-UnrecognizedThing", "Write-Output 'unterminated" })
        {
            var before = approvals.Count;
            var original = "Set-Content './sentinel.txt' 'must not run'; " + script;
            var result = await Run(original);
            check(!result.Success && result.FailureKind == "denied" && approvals.Count == before + 1 &&
                approvals.Last().RiskLevel == ToolRiskLevel.Unassessed &&
                approvals.Last().Risk.Length > 0 && !approvals.Last().Risk.Contains("重大破坏") &&
                approvals.Last().Details.Contains(original) && !File.Exists(Path.Combine(tools.Workspace, "sentinel.txt")),
                "unassessed execution is labelled for review and still denied before any source runs: " + script);
        }
        foreach (var script in new[] { "Format-Volume -DriveLetter Z", "Remove-Item '*.txt' -Recurse", "Set-MpPreference -DisableRealtimeMonitoring $true", "node render-check.js; Clear-Disk -Number 999 -RemoveData" })
        {
            var before = approvals.Count;
            var result = await Run(script);
            check(!result.Success && approvals.Count == before + 1 && approvals.Last().Risk.Length > 0 &&
                approvals.Last().RiskLevel == ToolRiskLevel.Severe,
                "identified dangerous actions retain severe classification and manual denial: " + script);
        }
        policy.SetEnabled(false);
        var count = approvals.Count;
        check(!(await Run("Get-Content './sample.ps1'")).Success && approvals.Count == count + 1 && approvals.Last().Risk.Length == 0,
            "automatic approval off keeps ordinary confirmation without falsely labelling script-file reads");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { await ShellRiskInspection.InspectAsync(tools.Workspace, "Set-Content './sentinel.txt' x", cancelled.Token); throw new Exception("Expected cancelled inspection"); }
        catch (OperationCanceledException) { check(!File.Exists(Path.Combine(tools.Workspace, "sentinel.txt")), "cancelled inspection never executes source or returns automatic approval"); }
    }
}
