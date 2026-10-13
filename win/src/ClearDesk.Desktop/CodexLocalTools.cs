using System.IO;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// All API planners share the existing native tool/approval runtime. Replacing
// this adapter does not change provider HTTP, component state, or the UI.
public sealed class CodexLocalTools(string dataRoot, Func<string>? cliPath = null) : ILocalToolRuntime
{
    public async Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation)
    {
        LocalTools.ValidateCalls([call]);
        var job = Path.Combine(dataRoot, "tool-jobs", Guid.NewGuid().ToString("N"));
        try
        {
            var planner = new CodexPlanner(job, cliPath: cliPath, toolUserRequest: userRequest,
                toolWorkspace: Path.Combine(dataRoot, "agent-workspace"));
            var result = await planner.PlanAsync(call.Instruction, DesktopState.Initial, new(0, 0, 1600, 1000), cancellation);
            if (result.Actions.Length != 0 || string.IsNullOrWhiteSpace(result.Reply) || result.Reply.Length > 16384)
                throw new InvalidDataException("共享工具没有返回可核验的执行结果，组件计划未执行。");
            return new(call.Id, true, result.Reply);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException or ArgumentException)
        {
            // Native runtime errors are sanitized by CodexPlanner. Never return
            // arbitrary provider/process output, environment or credentials.
            return new(call.Id, false, "本机工具未完成：" + error.Message[..Math.Min(error.Message.Length, 500)]);
        }
        finally { if (Directory.Exists(job)) Directory.Delete(job, true); }
    }
}
