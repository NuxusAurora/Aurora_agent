using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aurora.Tools;

// Local session policy: neither the provider nor tool arguments can enable it.
public sealed class ToolApprovalPolicy(Func<ToolApproval, CancellationToken, Task> notifyRisk)
{
    private int _enabled;
    public bool Enabled => Volatile.Read(ref _enabled) != 0;
    public void SetEnabled(bool enabled) => Interlocked.Exchange(ref _enabled, enabled ? 1 : 0);
    public const string EnableWarning = "一键批准已开启（仅本次运行）。操作可能覆盖文件、上传私人数据或产生不可撤回的后果；取消不会回滚已完成操作。风险识别不能保证发现所有危险；重大破坏及隐藏命令仍需单独批准。";

    internal async Task<bool> ApproveAsync(ToolApproval operation, bool needsApproval,
        Func<ToolApproval, CancellationToken, Task<bool>>? approve, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (Enabled && operation.Risk.Length == 0)
        {
            if (!needsApproval) return true;
            await notifyRisk(operation with { Risk = RiskNotice(operation.Tool) }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            // Turning the switch off during a notice restores manual approval.
            if (Enabled) return true;
        }
        if (!needsApproval && operation.Risk.Length == 0) return true;
        return approve is not null && await approve(operation, cancellation);
    }

    private static string RiskNotice(string tool) => tool switch
    {
        "write_file" or "edit_file" => "文件修改可能覆盖原有内容。",
        "run_shell" => "命令使用你的 Windows 账户，可能修改文件、系统设置或联网；已产生的影响无法自动撤回。",
        "view_image" => "图片将上传到网关及模型服务，可能包含私人信息。",
        "browser_upload" => "文件将交给目标网站，上传后可能无法撤回。",
        "fetch_url" or "open_url" or "search_wallpapers" or "download_image" => "网络请求会向目标服务暴露连接信息；远程内容可能不可信。",
        "read_file" or "list_files" or "search_files" => "读取的文件信息可能进入模型上下文，包含私人数据。",
        "set_wallpaper" or "set_taskbar_autohide" => "将更改桌面设置。",
        _ => "窗口、网页或桌面操作可能读取私人信息、提交内容或修改数据；外部副作用可能无法撤回。"
    };

    // Conservative local screening, not an OS sandbox or a proof of safety.
    internal static string SevereRisk(string tool, JsonElement arguments, string details, string? path = null)
    {
        if (tool is "write_file" or "edit_file" && path is not null && CriticalPath(path))
            return "目标位于系统或程序目录，写入可能破坏系统、应用或启动配置。";
        if (tool == "run_shell")
        {
            var script = arguments.GetProperty("script").GetString()!;
            var text = script.Replace("`", "");
            // A hyphen continues a PowerShell command name: Format-Table/List
            // are output formatters, not the disk command format/Format-Volume.
            if (Matches(text, @"\b(format(-volume)?(?![\w-])|diskpart|clear-disk|initialize-disk|remove-partition|bcdedit|bcdboot|bootrec|cipher\s+/w|vssadmin|wbadmin|manage-bde)\b"))
                return "可能破坏磁盘、分区、启动配置或备份，造成大量数据丢失或系统无法启动。";
            if ((Matches(text, @"\b(remove-item|del|erase|rd|rmdir|rm|ri)\b") &&
                Matches(text, @"(-r(ec(urse)?)?\b|/s\b|\*|\$env:(userprofile|homedrive)|\$home\b|[a-z]:\\['""\s;]*(?:$|;))")) || Matches(text, @"\b(Delete(File|Directory)?|DeleteSubKey(Tree)?)\s*\("))
                return "删除操作可能不可恢复；批量或递归删除可能造成大量数据丢失。";
            if (Matches(text, @"\b(set-mppreference|add-mppreference|disable-.+|stop-service|set-service|reg(\.exe)?\s+(add|delete|import|restore)|netsh|takeown|icacls)\b") || Matches(text, @"(HKLM|HKCU|HKEY_|Registry(LocalMachine|Key)|PhysicalDrive|\\Windows\\|\\Program Files|\$env:(windir|systemroot|programfiles)|[a-z]:\\(bootmgr|boot\.ini|ntldr|Boot\\))"))
                return "可能修改系统、安全保护或关键权限，导致计算机受损或失去保护。";
            if (Matches(text, @"\b(iex|invoke-expression|invoke-command|start-process|powershell|pwsh|cmd|wscript|cscript|mshta|rundll32|regsvr32|python|node|bash|wsl)\b") ||
                Matches(text, @"(-e(nc(odedcommand)?)?\b|frombase64string|scriptblock|assembly\s*\]::load|add-type|downloadstring|\.ps1\b|\.exe\b|[&]|\.\s+['""\w$])"))
                return "命令会执行其他程序、脚本或动态内容，无法排除重大破坏风险，请核对完整命令。";
        }
        else if (tool is "invoke_control" or "set_control_value" or "click_window" or "key_window" or "type_window" or "drag_window" or "browser_click" or "browser_key" or "browser_type" or "browser_select")
        {
            if (Matches(details, @"(格式化|清空磁盘|删除所有|全部删除|永久删除|恢复出厂|重置此电脑|关闭.{0,8}(防护|防火墙)|擦除|format\s+(disk|drive|volume)|delete\s+all|permanent.{0,5}delet|factory\s+reset|disable.{0,12}(security|firewall|protection))"))
                return "目标操作可能大量删除数据、重置系统或关闭安全保护。";
        }
        return "";
    }
    private static bool Matches(string value, string pattern) => Regex.IsMatch(value, pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static bool CriticalPath(string path)
    {
        if (Path.GetDirectoryName(path)?.Equals(Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase) == true) return true;
        return new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
            .Where(root => !string.IsNullOrWhiteSpace(root)).Any(root => ToolPaths.Inside(path, root));
    }
}
