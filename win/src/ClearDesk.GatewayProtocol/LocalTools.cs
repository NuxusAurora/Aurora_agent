using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClearDesk.GatewayProtocol;

public sealed record LocalToolCall(string Id, string Name, string Instruction);
public sealed record ToolImage(string MediaType, string Base64, int Width, int Height);
public sealed record LocalToolResult(string Id, bool Success, string Output,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ToolImage? Image = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureKind = null);
public sealed record LocalToolTurn(LocalToolCall[] Calls, LocalToolResult[] Results,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderContinuation = null);

// The API contract owns no processes, approvals, credentials or desktop state.
public enum LocalToolStage { Waiting, Preparing, AwaitingApproval, Executing }
public enum ToolPermissionMode { Manual, Automatic, FullAccess }

public interface ILocalToolRuntime
{
    Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation);
    Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation, Action<LocalToolStage>? progress)
        => ExecuteAsync(userRequest, call, cancellation);
}

public static class LocalTools
{
    public const string Name = "use_local_tools";
    public static object Definition => new
    {
        type = "function", function = new
        {
            name = Name,
            description = "Execute a concrete task using the user's shared local computer tools: terminal, files, web, images, browser and configured plugins. Local runtime performs permission review and returns observed results. Only act within the current user's request. Aurora component settings use the final action plan.",
            parameters = new
            {
                type = "object", additionalProperties = false,
                properties = new { instruction = new { type = "string", description = "Concrete operation and required verification, within the user's original request." } },
                required = new[] { "instruction" }
            }
        }
    };
    public static void ValidateCalls(LocalToolCall[] calls, bool largeFiles = true)
    {
        if (calls is not { Length: >= 1 and <= 4 } || calls.Any(call => call is null ||
            (call.Name != Name && !NativeToolCatalog.Contains(call.Name)) || call.Id is not { Length: >= 1 and <= 100 } ||
            call.Id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')) ||
            string.IsNullOrWhiteSpace(call.Instruction) || call.Instruction.Length > (call.Name == Name ? 4000 : NativeToolCatalog.MaximumArgumentsLength(call.Name, largeFiles))) ||
            calls.Select(call => call.Id).Distinct(StringComparer.Ordinal).Count() != calls.Length)
            throw new InvalidDataException("AI返回无效的本机工具调用。");
        foreach (var call in calls.Where(call => call.Name != Name)) NativeToolCatalog.Arguments(call, largeFiles);
    }
    public static void ValidateHistory(LocalToolTurn[]? history, bool largeFiles = true)
    {
        if (history is null) return;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var turn in history)
        {
            if (turn is null) throw new ArgumentException("工具记录不可用。");
            ValidateCalls(turn.Calls, largeFiles);
            if (turn.Results is null || turn.Results.Length != turn.Calls.Length) throw new ArgumentException("工具结果与调用不匹配。");
            var recoverableFailureInBatch = false;
            for (var index = 0; index < turn.Calls.Length; index++)
            {
                var result = turn.Results[index];
                if (!ids.Add(turn.Calls[index].Id) || result is null || result.Id != turn.Calls[index].Id ||
                    result.Output is not { Length: >= 1 and <= 16384 }) throw new ArgumentException("工具结果身份或长度无效。");
                if (result.FailureKind is not null && (result.Success || result.FailureKind is not ("denied" or "policy" or "unavailable" or "execution" or "timeout" or "edit_conflict" or "file_conflict" or "input_error" or "read_error" or "command_failed" or "not_executed")))
                    throw new ArgumentException("工具失败类型无效。");
                if (result.FailureKind == "edit_conflict")
                {
                    if (turn.Calls[index].Name != "edit_file") throw new ArgumentException("文件冲突类型只能来自文本替换。");
                    recoverableFailureInBatch = true;
                }
                if (result.FailureKind == "file_conflict" && turn.Calls[index].Name is not ("write_file" or "edit_file")) throw new ArgumentException("文件冲突来源无效。");
                if (result.FailureKind == "read_error" && !ToolFailurePolicy.IsReadOnly(turn.Calls[index].Name)) throw new ArgumentException("只读错误来源无效。");
                if (result.FailureKind == "command_failed" && turn.Calls[index].Name != "run_shell") throw new ArgumentException("命令失败来源无效。");
                if (ToolFailurePolicy.IsRecoverable(result.FailureKind)) recoverableFailureInBatch = true;
                if (result.FailureKind == "not_executed" && !recoverableFailureInBatch) throw new ArgumentException("未执行标记必须跟随同批可修正错误。");
                if (result.Image is { } image)
                {
                    if (!result.Success || turn.Calls[index].Name != "view_image" || image.MediaType != "image/jpeg" ||
                        image.Width is < 1 or > 1280 || image.Height is < 1 or > 1280 || image.Base64 is not { Length: >= 4 and <= 175000 })
                        throw new ArgumentException("图片结果身份、格式、数量或尺寸无效。");
                    byte[] pixels;
                    try { pixels = Convert.FromBase64String(image.Base64); } catch (FormatException) { throw new ArgumentException("图片编码无效。"); }
                    if (pixels.Length is < 4 or > 131072 || pixels[0] != 0xff || pixels[1] != 0xd8 || pixels[^2] != 0xff || pixels[^1] != 0xd9)
                        throw new ArgumentException("图片缩略图格式无效。");
                }
            }
        }
    }
    public static LocalToolCall[] Parse(JsonElement values, bool largeFiles = true)
    {
        if (values.ValueKind != JsonValueKind.Array) throw new InvalidDataException("工具调用格式无效。");
        var calls = values.EnumerateArray().Select(value =>
        {
            if (value.GetProperty("type").GetString() != "function") throw new InvalidDataException("工具类型无效。");
            var function = value.GetProperty("function");
            using var arguments = JsonDocument.Parse(function.GetProperty("arguments").GetString()!);
            if (function.GetProperty("name").GetString() != Name)
                return new LocalToolCall(value.GetProperty("id").GetString()!, function.GetProperty("name").GetString()!,
                    JsonSerializer.Serialize(arguments.RootElement, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            var fields = arguments.RootElement.EnumerateObject().ToArray();
            if (fields.Length != 1 || fields[0].Name != "instruction" || fields[0].Value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("工具参数无效。");
            return new LocalToolCall(value.GetProperty("id").GetString()!, function.GetProperty("name").GetString()!, fields[0].Value.GetString()!);
        }).ToArray();
        ValidateCalls(calls, largeFiles); return calls;
    }
    public static object Wire(LocalToolCall call) => new
    {
        id = call.Id, type = "function", function = new
        { name = call.Name, arguments = call.Name == Name ? JsonSerializer.Serialize(new { instruction = call.Instruction }) : call.Instruction }
    };
}
