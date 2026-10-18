using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class FullAccessChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var confirmations = 0;
        var policy = new ToolApprovalPolicy((_, _) => Task.CompletedTask);
        Task<bool> Deny(ToolApproval _, CancellationToken token) { token.ThrowIfCancellationRequested(); confirmations++; return Task.FromResult(false); }
        var script = new ToolApproval("运行项目预览", "run_shell", "node render-check.js", "未核验的脚本") { RiskLevel = ToolRiskLevel.Unassessed };
        check(policy.Mode == ToolPermissionMode.Manual && !policy.Enabled, "permission mode defaults to manual");
        policy.SetMode(ToolPermissionMode.FullAccess);
        check(await policy.ApproveAsync(script, true, Deny, default) && confirmations == 0, "explicit full access approves project scripts without a manual prompt");
        var destructive = new ToolApproval("分类验收，不执行", "run_shell", "Format-Volume -DriveLetter Z", "已识别的磁盘风险");
        check(await policy.ApproveAsync(destructive, true, Deny, default) && confirmations == 0, "full-access policy covers risk classifications without executing the dangerous sample");
        policy.SetEnabled(true);
        check(policy.Mode == ToolPermissionMode.Automatic && !await policy.ApproveAsync(script, true, Deny, default), "ordinary automatic mode still requires review of unknown scripts");
        policy.SetEnabled(false);
        check(!await policy.ApproveAsync(script, true, Deny, default), "switching back to manual revokes full access for subsequent operations");
        check(new ToolApprovalPolicy((_, _) => Task.CompletedTask).Mode == ToolPermissionMode.Manual, "a new client session never inherits full access");
        using (var cancelled = new CancellationTokenSource())
        {
            policy.SetMode(ToolPermissionMode.FullAccess); cancelled.Cancel();
            try { await policy.ApproveAsync(script, true, Deny, cancelled.Token); throw new Exception("Cancellation expected"); }
            catch (OperationCanceledException) { check(true, "full access retains request cancellation"); }
        }
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = false;
        policy.SetMode(ToolPermissionMode.Automatic);
        var pending = policy.ApproveAsync(script, true, async (_, token) =>
        {
            waiting.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); return false; }
            finally { closed = true; }
        }, default);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));
        policy.SetMode(ToolPermissionMode.FullAccess);
        check(await pending.WaitAsync(TimeSpan.FromSeconds(3)) && closed, "selecting full access releases and cleans up an already pending confirmation");
        policy.SetMode(ToolPermissionMode.Automatic);
        var refused = await policy.ApproveAsync(script, true, (_, _) =>
        { policy.SetMode(ToolPermissionMode.FullAccess); return Task.FromResult(false); }, default);
        check(!refused, "a completed manual refusal is not overridden or replayed by a mode change");
        policy.SetMode(ToolPermissionMode.Automatic);
        var deniedDuringClose = policy.ApproveAsync(script, true, async (_, token) =>
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            catch (OperationCanceledException) { return false; }
            return true;
        }, default);
        policy.SetMode(ToolPermissionMode.FullAccess);
        check(!await deniedDuringClose.WaitAsync(TimeSpan.FromSeconds(3)), "a refusal returned during dialog cleanup wins over full access");
        policy.SetMode(ToolPermissionMode.Automatic);
        var leaving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var revoked = policy.ApproveAsync(script, true, async (_, token) =>
        {
            leaving.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); return false; }
            finally { policy.SetMode(ToolPermissionMode.Manual); }
        }, default);
        await leaving.Task.WaitAsync(TimeSpan.FromSeconds(3));
        policy.SetMode(ToolPermissionMode.FullAccess);
        check(!await revoked.WaitAsync(TimeSpan.FromSeconds(3)), "leaving full access while a pending dialog closes does not retain a stale grant");
        policy.SetMode(ToolPermissionMode.FullAccess);
        try { policy.SetMode((ToolPermissionMode)99); throw new Exception("Invalid mode expected"); }
        catch (ArgumentOutOfRangeException) { check(policy.Mode == ToolPermissionMode.FullAccess, "invalid permission modes cannot change the current choice"); }

        var data = Path.Combine(root, "full-access-data");
        using var tools = new NativeToolRuntime(data, Deny, approvalPolicy: policy);
        File.WriteAllText(Path.Combine(tools.Workspace, "preview.js"), "require('fs').writeFileSync('preview-result.txt','verified'); console.log('preview completed');");
        var stages = new List<LocalToolStage>();
        var before = confirmations;
        var result = await tools.ExecuteAsync("运行项目预览", new("preview", "run_shell", JsonSerializer.Serialize(new { working_directory = ".", script = "node preview.js", timeout_seconds = 10 })), default, stages.Add);
        check(result.Success && File.ReadAllText(Path.Combine(tools.Workspace, "preview-result.txt")) == "verified" && confirmations == before && !stages.Contains(LocalToolStage.AwaitingApproval),
            "full access runs a real benign Node preview with no confirmation stage");
        var protectedRead = await tools.ExecuteAsync("检查本机连接保护", new("protected", "read_file", JsonSerializer.Serialize(new { path = Path.Combine(data, "gateway.json") })), default);
        check(!protectedRead.Success && confirmations == before, "full access keeps application credential storage protected");
        var invalid = await tools.ExecuteAsync("检查参数约束", new("invalid", "run_shell", "{\"working_directory\":\".\",\"script\":\"exit 0\",\"timeout_seconds\":121}"), default);
        check(!invalid.Success, "full access keeps tool argument and timeout validation");
    }
}
