using System.Text.Json;

namespace ClearDesk.GatewayProtocol;

// Pure history policy; executors alone classify a confirmed no-write edit conflict.
public sealed record ToolFailureState(LocalToolResult? BlockingFailure, LocalToolCall? PendingEdit)
{
    public bool CanUseTools => BlockingFailure is null;
}

public static class ToolFailurePolicy
{
    public static ToolFailureState Inspect(IEnumerable<LocalToolTurn>? history)
    {
        LocalToolResult? blocking = null; LocalToolCall? pending = null;
        foreach (var turn in history ?? [])
        {
            var conflictInBatch = false;
            for (var i = 0; i < turn.Calls.Length; i++)
            {
                var call = turn.Calls[i]; var result = turn.Results[i];
                if (result.Success)
                {
                    if (pending is not null && call.Name == "read_file" && SamePath(call, pending)) pending = null;
                }
                else if (call.Name == "edit_file" && result.FailureKind == "edit_conflict")
                { pending = call; conflictInBatch = true; }
                else if (!(conflictInBatch && result.FailureKind == "not_executed")) blocking ??= result;
            }
        }
        return new(blocking, pending);
    }
    public static void ValidateNext(IEnumerable<LocalToolTurn>? history, LocalToolCall[] calls)
    {
        var state = Inspect(history);
        if (!state.CanUseTools) throw new InvalidDataException("工具已被拒绝或执行失败，不能继续操作。");
        if (state.PendingEdit is { } pending && calls.Any(call => call.Name != "read_file" || !SamePath(call, pending)))
            throw new InvalidDataException("替换位置需要重新确认，必须先读回同一文件，再提交修正后的修改。");
    }
    public static string PathOf(LocalToolCall call)
    { using var args = JsonDocument.Parse(call.Instruction); return args.RootElement.GetProperty("path").GetString()!; }
    private static bool SamePath(LocalToolCall a, LocalToolCall b)
    {
        static string Normalize(string path)
        {
            path = path.Replace('\\', '/');
            while (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
            return path;
        }
        // Do not resolve client paths on the gateway's different operating system.
        return StringComparer.OrdinalIgnoreCase.Equals(Normalize(PathOf(a)), Normalize(PathOf(b)));
    }
}
