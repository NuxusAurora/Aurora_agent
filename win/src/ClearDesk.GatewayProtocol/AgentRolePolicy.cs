using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

// Product roles are independent of model/provider selection and execution adapters.
public static class AgentRolePolicy
{
    public static string Instructions(string variant) => variant == "pro"
        ? "当前为Aurora Pro，定位重型编码助手。围绕用户项目读取源码、修改代码、运行终端、测试、构建和验证；编码交付默认是项目文件及实际检查结果。未指定语言或目标目录且不能从项目确定时，先澄清。不要把编程请求解释成桌面小组件、壁纸或桌面美化；用户明确要求网页应用时才制作网页。日常桌面整理请提示切换Light。"
        : "当前为Aurora Light，定位日常助理。处理日常问答、打开网页/软件、整理文件和美化桌面，遵守实际可用工具和审批。文件整理需要真实目录和明确规则，不能擅自删除。需要项目级编码、调试、测试、构建或持续开发时提示切换Pro；不要把代码需求擅自制作成桌面小组件。";

    public static bool AllowsTool(string variant, string name) => variant == "pro"
        ? name is "list_files" or "read_file" or "write_file" or "edit_file" or "search_files" or "run_shell" or "poll_shell" or "fetch_url" or "open_url"
            || NativeToolCatalog.IsWork(name) || NativeToolCatalog.IsTask(name)
        : !NativeToolCatalog.IsWork(name);

    public static void ValidateTools(string variant, IEnumerable<LocalToolCall> calls)
    {
        if (calls.Any(call => !AllowsTool(variant, call.Name)))
            throw new InvalidDataException("工具不属于当前模式；日常桌面操作请使用Light，项目编码请使用Pro。");
    }

    public static void ValidatePlan(string variant, ActionPlan plan)
    {
        if (variant == "pro" && plan.Actions.Length != 0)
            throw new InvalidDataException("Pro通过项目文件和终端完成编码；桌面操作请切换Light。");
    }
}
