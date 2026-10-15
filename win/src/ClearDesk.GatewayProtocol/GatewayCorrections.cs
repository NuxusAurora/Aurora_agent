using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClearDesk.GatewayProtocol;

public sealed record GatewayCorrection(string Code, string Fingerprint, string? Tool = null);

// Closed feedback for an unexecuted model proposal; never exposes provider text or reasoning.
public static class GatewayCorrections
{
    public static bool Valid(GatewayCorrection value) => value.Code is "invalid_tool_arguments" or "invalid_plan" or "duplicate_tool_id" or "wrong_mode" or "observation_required" &&
        value.Fingerprint is { Length: 64 } && value.Fingerprint.All(char.IsAsciiHexDigit) &&
        (value.Tool is null || NativeToolCatalog.Contains(value.Tool) || value.Tool is LocalTools.Name or "submit_plan");
    public static string Describe(GatewayCorrection value) => value.Code switch
    {
        "observation_required" => "上一轮未执行：需要先读回冲突的同一文件，或失败命令工作目录内的实际状态；本轮只能使用提供的只读工具，观测成功后再修正原任务。",
        "duplicate_tool_id" => "上一轮使用了已经执行或跳过的工具ID，未执行本轮调用。需要新的调用ID，不得重放已经完成的操作。",
        "wrong_mode" => "上一轮工具或动作不属于当前模式，未执行。请按当前工具目录修正；缺少能力时如实说明，不假称已执行。",
        "invalid_tool_arguments" => "上一轮工具参数不符合目录，未执行。请核对工具名、所有必填字段、字段类型与范围，重新给出有效调用。",
        _ => "上一轮最终计划格式无效，未执行。请按当前JSON schema修正reply/actions/task_complete/memory_changes，不编造结果。"
    };
    public static GatewayCorrection Create(string code, JsonElement answer)
    {
        var parts = new List<string>(); string? tool = null;
        if (answer.ValueKind == JsonValueKind.Object)
        {
            if (answer.TryGetProperty("content", out var content)) parts.Add(content.GetRawText());
            if (answer.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
                foreach (var call in calls.EnumerateArray())
                {
                    if (call.ValueKind == JsonValueKind.Object && call.TryGetProperty("function", out var function))
                    {
                        parts.Add(function.GetRawText()); // IDs and private reasoning do not affect progress.
                        if (function.ValueKind == JsonValueKind.Object && function.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                            name.GetString() is { } candidate && (NativeToolCatalog.Contains(candidate) || candidate is LocalTools.Name or "submit_plan")) tool ??= candidate;
                    }
                    else parts.Add(call.GetRawText());
                }
        }
        return new(code, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts)))), tool);
    }
}
