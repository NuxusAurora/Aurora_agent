using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class OrganizationChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var adapter = new Adapter(); var allow = true; ToolApproval? observed = null;
        using var runtime = new NativeToolRuntime(Path.Combine(root, "organization"), (approval, _) => { observed = approval; return Task.FromResult(allow); }, organization: adapter);
        async Task<LocalToolResult> Run(string name, object args) => await runtime.ExecuteAsync("极简风格整理桌面", new(Guid.NewGuid().ToString("N"), name, JsonSerializer.Serialize(args)), default);
        check(runtime.DesktopOrganizationAvailable && !runtime.DesktopCreationAvailable, "organization and wallpaper capabilities are independent");
        var call = new LocalToolCall("denied", "set_taskbar_autohide", "{\"enabled\":true}");
        try { NativeToolCatalog.ValidateMode([call], true); check(false, "capability rejection"); }
        catch (InvalidDataException) { check(true, "legacy native client cannot receive organization tools"); }
        check(NativeToolCatalog.DefinitionsFor(false, organization: true).Length == NativeToolCatalog.Definitions.Length + 4, "only declared capability adds the four organization tools");
        allow = false; var denied = await Run("set_taskbar_autohide", new { enabled = true });
        check(!denied.Success && adapter.Calls == 0 && observed!.UserRequest == "极简风格整理桌面", "organization denial preserves OS state and receives exact original request");
        allow = true;
        check(!(await Run("set_taskbar_autohide", new { enabled = "true" })).Success && adapter.Calls == 0, "taskbar requires explicit typed boolean before approval or mutation");
        check(!(await Run("pin_recent_apps", new { count = 9, appearance = "light" })).Success, "recent dock cannot request more than eight candidates");
        check(!(await Run("pin_recent_apps", new { count = 8, appearance = "light", path = "guessed.exe" })).Success, "model cannot insert arbitrary recent software paths");
        await using (var request = await runtime.OpenRequestAsync(default))
        {
            check((await Run("read_recent_apps", new { })).Success && observed!.Details.Contains("current user"), "recent history read uses adapter and explicit approval");
            var pinned = await Run("pin_recent_apps", new { count = 8, appearance = "dark" });
            check(pinned.Success && ToolOutcomeSummary.Describe(new("p", "pin_recent_apps", "{}"), pinned).Contains("可用记录不足"), "partial recent history yields truthful saved count and report");
            check(observed!.Details.Contains("resolved fixture targets"), "pin confirmation describes actual local targets");
        }
        check(adapter.Resets == 2, "request start and disposal clear observed candidates");
        var set = await Run("set_taskbar_autohide", new { enabled = true });
        check(set.Success && ToolOutcomeSummary.Describe(call, set).Contains("自动隐藏已开启"), "verified taskbar state produces observed completion report");
        check(ToolOutcomeSummary.Describe(call, new("x", true, "{}" )).StartsWith("未验证"), "successful transport without readback is never reported as verified");
        check(ToolOutcomeSummary.Describe(call, new("x", false, "用户拒绝")).Contains("未完成"), "denial appears explicitly in the final report");
        using var unavailable = new NativeToolRuntime(Path.Combine(root, "without-org"), (_, _) => Task.FromResult(true));
        check(!(await unavailable.ExecuteAsync("整理桌面", call, default)).Success, "missing platform adapter fails closed before execution");
    }
    private sealed class Adapter : IDesktopOrganizationAdapter
    {
        internal int Calls, Resets;
        public void Reset() => Resets++;
        public string Describe(string tool, JsonElement args) => tool == "pin_recent_apps" ? "resolved fixture targets" : "current user";
        public Task<string> ExecuteAsync(string tool, JsonElement args, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Calls++;
            return Task.FromResult(tool == "pin_recent_apps" ? "{\"verified\":true,\"count\":2,\"requested\":8,\"names\":[\"A\",\"B\"],\"partial\":true}" :
                tool == "read_recent_apps" ? "{\"count\":2}" : "{\"verified\":true,\"autohide\":true}");
        }
    }
}
