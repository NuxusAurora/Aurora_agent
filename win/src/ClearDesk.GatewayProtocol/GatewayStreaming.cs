using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

// Only closed activity codes cross the progress boundary; model text stays private.
public sealed record GatewayStreamEvent(string Type, string? Activity = null, GatewayReply? Reply = null, GatewayError? Error = null);

public static class GatewayStreaming
{
    public const string MediaType = "application/x-ndjson";
    public static readonly JsonSerializerOptions Options = new(JsonData.Options) { WriteIndented = false };
    public static string Describe(string activity) => activity switch
    {
        "connecting" => "正在等待模型回复…",
        "thinking" => "模型正在思考…",
        "planning" => "模型正在生成回复…",
        "checking" => "正在检查模型结果…",
        _ => throw new InvalidDataException("网关返回无效进度。")
    };
    public static async Task<GatewayReply> ReadAsync(Stream input, Action<string>? progress, CancellationToken cancellation)
    {
        using var reader = new StreamReader(input, leaveOpen: true);
        GatewayReply? reply = null;
        string? lastActivity = null;
        while (await reader.ReadLineAsync(cancellation) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (reply is not null) throw new InvalidDataException("网关在最终结果后继续返回数据。");
            var item = JsonSerializer.Deserialize<GatewayStreamEvent>(line, Options) ?? throw new InvalidDataException("网关返回空流事件。");
            cancellation.ThrowIfCancellationRequested();
            switch (item.Type)
            {
                case "progress" when item.Activity is not null && item.Reply is null && item.Error is null:
                    var text = Describe(item.Activity);
                    // Older gateways emit connecting twice per round. Once a stage
                    // is visible, a later connecting event cannot reset that stage.
                    if (item.Activity == lastActivity || item.Activity == "connecting" && lastActivity is not null) break;
                    lastActivity = item.Activity;
                    progress?.Invoke(text);
                    break;
                case "result" when item.Reply is not null && item.Activity is null && item.Error is null:
                    reply = item.Reply;
                    break;
                case "error" when item.Error is not null && item.Activity is null && item.Reply is null:
                    // Do not reflect arbitrary proxy/server text into chat.
                    throw new InvalidOperationException(item.Error.Code switch
                    {
                        "login_failed" or "space_identity" => "登录凭据或 API key已失效，请打开「登录」重新连接。",
                        "space_unavailable" => "空间账号服务暂不可用，请稍后重试。",
                        "invalid_tool_arguments" => "AI返回的工具参数不符合当前客户端能力，未执行操作。",
                        "edit_recheck_required" => "修改位置需要重新确认，请先读回同一文件再继续。",
                        "tool_recheck_required" => "需要先读回操作目标或工作目录内的实际状态，再继续。",
                        "quota" => "Aurora令牌额度不足，请在服务端调整或重新签发。",
                        "variant_forbidden" => "当前Aurora令牌没有使用这个档位的权限。",
                        "busy" or "rate_limit" => "请求过于频繁或已有请求在执行，请稍后重试。",
                        "upstream_timeout" => "AI服务超时，未返回可执行计划。",
                        "model_context_exceeded" => "模型已达到上下文或可用输出上限；未执行不完整计划。",
                        _ => "AI网关请求未完成，未返回可执行计划。"
                    });
                default: throw new InvalidDataException("网关返回无效流事件。");
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return reply ?? throw new InvalidDataException("网关流提前结束，未返回完整计划。");
    }
}
