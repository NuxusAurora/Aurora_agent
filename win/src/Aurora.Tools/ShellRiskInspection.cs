using System.Text;
using System.Text.Json;

namespace Aurora.Tools;

internal static class ShellRiskInspection
{
    // Parse source as data. Only closed classifications cross back from the
    // isolated parser; neither parser output nor original source is invoked.
    internal static async Task<ToolRiskAssessment> InspectAsync(string directory, string script, CancellationToken cancellation)
    {
        string kind;
        try
        {
            using var source = typeof(ShellRiskInspection).Assembly.GetManifestResourceStream("Aurora.Tools.ShellRiskInspection")
                ?? throw new InvalidDataException("Shell inspection resource missing.");
            using var reader = new StreamReader(source, Encoding.UTF8);
            var packet = JsonSerializer.Serialize(new { inspector = await reader.ReadToEndAsync(cancellation), source = Convert.ToBase64String(Encoding.UTF8.GetBytes(script)) });
            const string bootstrap = "$inspectionPacket = [Console]::In.ReadToEnd() | ConvertFrom-Json; & ([ScriptBlock]::Create($inspectionPacket.inspector))";
            var result = await ShellTool.RunAsync(directory, JsonSerializer.SerializeToElement(new { script = bootstrap, timeout_seconds = 10 }), cancellation, packet);
            using var json = JsonDocument.Parse(result);
            kind = json.RootElement.GetProperty("stdout").GetString()?.Trim() ?? "unknown";
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { kind = "unknown"; }
        catch (Exception error) when (error is IOException or InvalidOperationException or JsonException)
        {
            cancellation.ThrowIfCancellationRequested();
            kind = "unknown";
        }
        return kind switch
        {
            "transparent" => new(""),
            "disk" => new("可能破坏磁盘、分区、启动配置或备份，造成大量数据丢失或系统无法启动。"),
            "delete" => new("删除操作可能不可恢复；批量、递归或目标不明的删除可能造成大量数据丢失。"),
            "system" => new("可能修改系统、安全保护或关键权限，导致计算机受损或失去保护。"),
            "execution" => new("将运行程序、脚本或动态内容，具体行为尚未核验。", ToolRiskLevel.Unassessed),
            _ => new("无法确定命令行为或操作目标，请核对完整内容。", ToolRiskLevel.Unassessed)
        };
    }
}
