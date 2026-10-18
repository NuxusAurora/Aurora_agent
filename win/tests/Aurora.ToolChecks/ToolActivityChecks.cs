using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class ToolActivityChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var stages = new List<LocalToolStage>();
        var approval = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var tools = new NativeToolRuntime(Path.Combine(root, "activity"), async (_, token) =>
        { started.TrySetResult(); return await approval.Task.WaitAsync(token); });
        var marker = Path.Combine(root, "activity-marker.txt");
        var write = new LocalToolCall("activity_write", "write_file", JsonSerializer.Serialize(new { path = marker, content = "approved", overwrite = false }));
        var pending = tools.ExecuteAsync("创建验收文件", write, default, stages.Add);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        check(stages.Last() == LocalToolStage.AwaitingApproval && !stages.Contains(LocalToolStage.Executing) && !File.Exists(marker),
            "pending approval reports waiting and cannot claim execution or create the file");
        approval.SetResult(true);
        var result = await pending;
        check(result.Success && stages.Last() == LocalToolStage.Executing && File.ReadAllText(marker) == "approved",
            "actual execution is reported only after explicit approval");

        stages.Clear();
        using (var denied = new NativeToolRuntime(Path.Combine(root, "activity-denied"), (_, _) => Task.FromResult(false)))
        {
            var deniedResult = await denied.ExecuteAsync("创建验收文件", write, default, stages.Add);
            check(deniedResult.FailureKind == "denied" && stages.Last() == LocalToolStage.AwaitingApproval && !stages.Contains(LocalToolStage.Executing),
                "denied approval never emits an execution stage");
        }
        stages.Clear();
        using (var stop = new CancellationTokenSource())
        using (var cancelled = new NativeToolRuntime(Path.Combine(root, "activity-cancelled"), async (_, token) =>
        { stop.Cancel(); await Task.Delay(Timeout.InfiniteTimeSpan, token); return true; }))
        {
            try { await cancelled.ExecuteAsync("创建验收文件", write, stop.Token, stages.Add); throw new Exception("Cancellation expected"); }
            catch (OperationCanceledException)
            { check(stages.Last() == LocalToolStage.AwaitingApproval && !stages.Contains(LocalToolStage.Executing), "cancelled confirmation publishes no late execution"); }
        }
        stages.Clear();
        using var gate = new SemaphoreSlim(0, 1);
        using (var queued = new NativeToolRuntime(Path.Combine(root, "activity-queued"), executionGate: gate))
        {
            var read = new LocalToolCall("activity_list", "list_files", "{\"path\":\".\"}");
            var waiting = queued.ExecuteAsync("读取验收目录", read, default, stages.Add);
            check(stages.SequenceEqual(new[] { LocalToolStage.Waiting }) && !waiting.IsCompleted, "shared execution gate reports queue wait instead of running a command");
            gate.Release();
            check((await waiting).Success && !stages.Contains(LocalToolStage.AwaitingApproval), "workspace operation requires no false approval wait");
        }
        stages.Clear();
        var policy = new ToolApprovalPolicy((_, _) => Task.CompletedTask); policy.SetEnabled(true);
        using (var automatic = new NativeToolRuntime(Path.Combine(root, "activity-auto"), (_, _) => throw new Exception("Unexpected confirmation"), approvalPolicy: policy))
        {
            var read = new LocalToolCall("activity_external", "read_file", JsonSerializer.Serialize(new { path = marker }));
            check((await automatic.ExecuteAsync("读取验收文件", read, default, stages.Add)).Success && !stages.Contains(LocalToolStage.AwaitingApproval),
                "automatic approval does not falsely report waiting for a user");
        }
    }
}
