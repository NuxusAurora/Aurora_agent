using System.Text.Json;

namespace ClearDesk.GatewayProtocol;

// Pure history policy; executors alone classify failures and confirmed side effects.
public sealed record ToolFailureState(LocalToolResult? BlockingFailure, LocalToolCall? PendingEdit, LocalToolCall? PendingCommand = null)
{
    public bool CanUseTools => BlockingFailure is null;
    public bool NeedsObservation => PendingEdit is not null || PendingCommand is not null;
    public string[]? AllowedNames => PendingEdit is not null ? ["read_file"] : PendingCommand is not null ? ["read_file", "list_files", "search_files", "read_office", "read_pdf"] : null;
}

public static class ToolFailurePolicy
{
    public static bool IsReadOnly(string name) => name is "read_file" or "list_files" or "search_files" or "fetch_url" or "search_wallpapers" or "image_info" or "analyze_wallpaper"
        or "list_windows" or "inspect_window" or "observe_window" or "browser_tabs" or "browser_inspect" or "read_taskbar_state" or "read_recent_apps"
        or "read_office" or "read_pdf" or "inspect_artifact" or "inspect_operation" or "list_artifacts" or "task_progress";
    public static bool IsRecoverable(string? kind) => kind is "edit_conflict" or "file_conflict" or "input_error" or "read_error" or "command_failed";
    public static bool ConfirmsNoChange(string? kind) => kind is "edit_conflict" or "file_conflict" or "input_error" or "read_error";
    public static bool NeedsRecheck(string? kind) => kind is "edit_conflict" or "file_conflict" or "command_failed";
    public static ToolFailureState Inspect(IEnumerable<LocalToolTurn>? history)
    {
        LocalToolResult? blocking = null; LocalToolCall? pending = null, command = null;
        foreach (var turn in history ?? [])
        {
            var conflictInBatch = false;
            for (var i = 0; i < turn.Calls.Length; i++)
            {
                var call = turn.Calls[i]; var result = turn.Results[i];
                if (result.Success)
                {
                    if (pending is not null && call.Name == "read_file" && SamePath(call, pending)) pending = null;
                    if (command is not null && IsCommandObservation(call, command)) command = null;
                }
                else if (IsRecoverable(result.FailureKind))
                {
                    if (result.FailureKind is "edit_conflict" or "file_conflict") pending = call;
                    if (result.FailureKind == "command_failed") command = call;
                    conflictInBatch = true;
                }
                else if (!(conflictInBatch && result.FailureKind == "not_executed")) blocking ??= result;
            }
        }
        return new(blocking, pending, command);
    }
    public static void ValidateNext(IEnumerable<LocalToolTurn>? history, LocalToolCall[] calls)
    {
        var state = Inspect(history);
        if (!state.CanUseTools) throw new InvalidDataException("工具已被拒绝或执行失败，不能继续操作。");
        if (state.PendingEdit is { } pending && calls.Any(call => call.Name != "read_file" || !SamePath(call, pending)))
            throw new InvalidDataException("替换位置需要重新确认，必须先读回同一文件，再提交修正后的修改。");
        if (state.PendingCommand is { } command && calls.Any(call => !IsCommandObservation(call, command)))
            throw new InvalidDataException("命令可能已有部分结果，必须先读取其工作目录内的实际状态，再修正命令或文件。");
    }
    public static string PathOf(LocalToolCall call)
    { using var args = JsonDocument.Parse(call.Instruction); return args.RootElement.GetProperty("path").GetString()!; }
    public static bool IsCommandObservation(LocalToolCall observation, LocalToolCall command)
    {
        if (observation.Name is not ("read_file" or "list_files" or "search_files" or "read_office" or "read_pdf")) return false;
        using var args = JsonDocument.Parse(command.Instruction);
        var root = Normalize(args.RootElement.GetProperty("working_directory").GetString()!);
        var path = Normalize(PathOf(observation));
        if (path.Split('/').Contains("..") && !StringComparer.OrdinalIgnoreCase.Equals(path, root)) return false;
        if (root is "" or ".") return !path.StartsWith('/') && !path.Contains(':') && path != ".." && !path.StartsWith("../", StringComparison.Ordinal);
        return StringComparer.OrdinalIgnoreCase.Equals(path, root) || path.StartsWith(root.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
    }
    private static string Normalize(string path)
    {
        path = path.Replace('\\', '/');
        while (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        return path.TrimEnd('/');
    }
    private static bool SamePath(LocalToolCall a, LocalToolCall b)
    {
        // Do not resolve client paths on the gateway's different operating system.
        return StringComparer.OrdinalIgnoreCase.Equals(Normalize(PathOf(a)), Normalize(PathOf(b)));
    }
}
