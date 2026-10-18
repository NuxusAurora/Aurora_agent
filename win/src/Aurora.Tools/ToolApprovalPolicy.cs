using System.Text.RegularExpressions;
using ClearDesk.GatewayProtocol;

namespace Aurora.Tools;

// Local session policy: neither the provider nor tool arguments can enable it.
public sealed class ToolApprovalPolicy(Func<ToolApproval, CancellationToken, Task> notifyRisk)
{
    private int _mode;
    private readonly object _modeGate = new();
    private TaskCompletionSource _modeChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ToolPermissionMode Mode => (ToolPermissionMode)Volatile.Read(ref _mode);
    public bool Enabled => Mode != ToolPermissionMode.Manual;
    public void SetEnabled(bool enabled) => SetMode(enabled ? ToolPermissionMode.Automatic : ToolPermissionMode.Manual);
    public void SetMode(ToolPermissionMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        TaskCompletionSource changed;
        lock (_modeGate)
        {
            if (Mode == mode) return;
            Volatile.Write(ref _mode, (int)mode);
            changed = _modeChanged;
            _modeChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        changed.TrySetResult();
    }
    public const string EnableWarning = "一键批准已开启（仅本次运行）。操作可能覆盖文件、上传私人数据或产生不可撤回的后果；取消不会回滚已完成操作。风险识别不能保证发现所有危险；重大破坏及隐藏命令仍需单独批准。";
    public const string FullAccessWarning = "完全访问已开启（仅本次运行）。已授权任务中的文件、联网、脚本及其他工具操作将自动批准，不再逐次确认；操作可能造成不可撤回的影响。";

    public async Task<bool> ApproveAsync(ToolApproval operation, bool needsApproval,
        Func<ToolApproval, CancellationToken, Task<bool>>? approve, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (Mode == ToolPermissionMode.FullAccess) return true;
        if (Mode == ToolPermissionMode.Automatic && operation.Risk.Length == 0)
        {
            if (!needsApproval) return true;
            await notifyRisk(operation with { Risk = RiskNotice(operation.Tool) }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            // Turning the switch off during a notice restores manual approval.
            if (Enabled) return true;
        }
        if (!needsApproval && operation.Risk.Length == 0) return true;
        if (approve is null) return false;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var pending = approve(operation, waiting.Token);
        try
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                Task changed;
                ToolPermissionMode mode;
                lock (_modeGate) { mode = Mode; changed = _modeChanged.Task; }
                // A completed refusal remains final; changing the mode does not replay it.
                if (pending.IsCompleted) return await pending;
                if (mode == ToolPermissionMode.FullAccess)
                {
                    waiting.Cancel();
                    try { if (!await pending) return false; } catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
                    cancellation.ThrowIfCancellationRequested();
                    return Mode == ToolPermissionMode.FullAccess;
                }
                await Task.WhenAny(pending, changed).WaitAsync(cancellation);
            }
        }
        finally
        {
            waiting.Cancel();
            try { await pending; } catch (OperationCanceledException) when (waiting.IsCancellationRequested) { }
        }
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
    public static string SevereRisk(string tool, string details, string? path = null)
    {
        if (tool is "write_file" or "edit_file" && path is not null && CriticalPath(path))
            return "目标位于系统或程序目录，写入可能破坏系统、应用或启动配置。";
        if (tool is "invoke_control" or "set_control_value" or "click_window" or "key_window" or "type_window" or "drag_window" or "browser_click" or "browser_key" or "browser_type" or "browser_select")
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
