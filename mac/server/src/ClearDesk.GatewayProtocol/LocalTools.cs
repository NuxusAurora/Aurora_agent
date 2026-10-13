using System.Text.Json;

namespace ClearDesk.GatewayProtocol;

public sealed record LocalToolCall(string Id, string Name, string Instruction);
public sealed record LocalToolResult(string Id, bool Success, string Output);
public sealed record LocalToolTurn(LocalToolCall[] Calls, LocalToolResult[] Results);

// The API contract owns no processes, approvals, credentials or desktop state.
public interface ILocalToolRuntime
{
    Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation);
}

public static class LocalTools
{
    public const string Name = "use_local_tools";
    public const int MaximumTurns = 8;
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
    public static void ValidateCalls(LocalToolCall[] calls)
    {
        if (calls is not { Length: >= 1 and <= 4 } || calls.Any(call => call is null ||
            (call.Name != Name && !NativeToolCatalog.Contains(call.Name)) || call.Id is not { Length: >= 1 and <= 100 } ||
            call.Id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')) ||
            string.IsNullOrWhiteSpace(call.Instruction) || call.Instruction.Length > (call.Name == Name ? 4000 : 32768)) ||
            calls.Select(call => call.Id).Distinct(StringComparer.Ordinal).Count() != calls.Length)
            throw new InvalidDataException("AI返回无效的本机工具调用。");
        foreach (var call in calls.Where(call => call.Name != Name)) NativeToolCatalog.Arguments(call);
    }
    public static void ValidateHistory(LocalToolTurn[]? history)
    {
        if (history is null) return;
        if (history.Length > MaximumTurns) throw new ArgumentException("工具回路超出本次请求的轮数限制。");
        var ids = new HashSet<string>(StringComparer.Ordinal); var length = 0;
        foreach (var turn in history)
        {
            if (turn is null) throw new ArgumentException("工具记录不可用。");
            ValidateCalls(turn.Calls);
            if (turn.Results is null || turn.Results.Length != turn.Calls.Length) throw new ArgumentException("工具结果与调用不匹配。");
            for (var index = 0; index < turn.Calls.Length; index++)
            {
                var result = turn.Results[index];
                if (!ids.Add(turn.Calls[index].Id) || result is null || result.Id != turn.Calls[index].Id ||
                    result.Output is not { Length: >= 1 and <= 16384 }) throw new ArgumentException("工具结果身份或长度无效。");
                length += result.Output.Length + turn.Calls[index].Instruction.Length;
            }
        }
        if (length > 65536) throw new ArgumentException("本次工具结果超出上下文限制。");
    }
    public static LocalToolCall[] Parse(JsonElement values)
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
        ValidateCalls(calls); return calls;
    }
    public static object Wire(LocalToolCall call) => new
    {
        id = call.Id, type = "function", function = new
        { name = call.Name, arguments = call.Name == Name ? JsonSerializer.Serialize(new { instruction = call.Instruction }) : call.Instruction }
    };
}
