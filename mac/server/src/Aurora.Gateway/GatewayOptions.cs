using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed record GatewayOptions(string DataDirectory, string AdminKey, string? DeepSeekKey, Uri Upstream,
    string LightModel = "deepseek-flash", string ProModel = "deepseek-flash",
    int TimeoutSeconds = 90, int MaxThinkingTimeoutSeconds = 300)
{
    public static GatewayOptions FromEnvironment()
    {
        var directory = Environment.GetEnvironmentVariable("AURORA_GATEWAY_DATA") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuroraMacGateway");
        var admin = Environment.GetEnvironmentVariable("AURORA_GATEWAY_ADMIN_KEY") ?? "";
        if (admin.Length < 43) throw new InvalidOperationException("请先生成至少32字节的随机管理密钥并设置AURORA_GATEWAY_ADMIN_KEY。");
        var options = new GatewayOptions(Path.GetFullPath(directory), admin, Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY"),
            GatewayValidation.Endpoint(Environment.GetEnvironmentVariable("AURORA_DEEPSEEK_URL") ?? "https://api.deepseek.com/"),
            Environment.GetEnvironmentVariable("AURORA_LIGHT_MODEL") ?? "deepseek-flash",
            Environment.GetEnvironmentVariable("AURORA_PRO_MODEL") ?? "deepseek-flash");
        if (options.LightModel.Length is < 1 or > 100 || options.ProModel.Length is < 1 or > 100)
            throw new InvalidOperationException("服务端模型配置无效。");
        return options;
    }
}
