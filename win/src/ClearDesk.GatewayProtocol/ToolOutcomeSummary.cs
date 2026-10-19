using System.Text.Json;

namespace ClearDesk.GatewayProtocol;

// Display evidence, not a model-written completion promise. No executable paths.
public static class ToolOutcomeSummary
{
    public static string Describe(LocalToolCall call, LocalToolResult result)
    {
        if (!result.Success) return "未完成（" + call.Name + "）：" + result.Output;
        // Generic shell success stays in tool history, not in the final reply.
        if (call.Name is not ("pin_recent_apps" or "set_taskbar_autohide" or "set_wallpaper" or "download_image")) return "";
        try
        {
            using var json = JsonDocument.Parse(result.Output); var value = json.RootElement;
            if (call.Name == "download_image") return "壁纸候选已下载并解码；来源：" + value.GetProperty("source").GetString() + "。是否应用以Windows读回为准。";
            if (!value.TryGetProperty("verified", out var verified) || verified.ValueKind != JsonValueKind.True) return "未验证（" + call.Name + "）：没有读回确认。";
            return call.Name switch
            {
                "pin_recent_apps" => "底栏：已固定" + value.GetProperty("count").GetInt32() + "个最近使用的软件（" +
                    string.Join("、", value.GetProperty("names").EnumerateArray().Select(name => name.GetString())) + "）。" +
                    (value.GetProperty("partial").GetBoolean() ? "可用记录不足请求数量。" : ""),
                "set_taskbar_autohide" => "任务栏：自动隐藏已" + (value.GetProperty("autohide").GetBoolean() ? "开启。" : "关闭。"),
                "set_wallpaper" => "壁纸：已应用并经Windows读回确认。",
                _ => ""
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        { return "未验证（" + call.Name + "）：读回结果不完整。"; }
    }
}
