using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class LoginRetentionChecks
{
    public static async Task Run(string root)
    {
        Directory.CreateDirectory(root);
        var checks = new List<string>();
        void Check(bool value, string label)
        {
            if (!value) throw new Exception(label);
            checks.Add(label); Console.WriteLine("PASS " + label);
        }
        var token = AccountProtocol.SessionPrefix + new string('a', 43);
        var expiry = DateTimeOffset.UtcNow.AddDays(20);
        foreach (var nickname in new[] { "小白", "中", "Aurora 用户", new string('中', 40) })
        {
            var quota = new TokenInfo("nickname-fixture", "fixture", expiry, ["light", "pro"], 10000, 0, 0, false);
            AccountProtocol.ValidateReply(new(token, nickname, expiry, quota));
            var path = Path.Combine(root, "nickname-" + checks.Count);
            GatewaySettings.Save(path, GatewaySettings.Create("https://nuxusaurora.cn/", token, nickname, expiry));
            Check(GatewaySettings.Load(path)!.Username == nickname, "space nickname survives login validation and encrypted restart: " + nickname.Length);
        }
        foreach (var nickname in new[] { "", new string('中', 41), "用户\n", "用\0户" })
        {
            var rejected = false;
            try { GatewaySettings.Create("https://nuxusaurora.cn/", token, nickname, expiry); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid space nickname rejected before persistence: " + nickname.Length);
            rejected = false;
            try { AccountProtocol.ValidateReply(new(token, nickname, expiry, new("fixture", "fixture", expiry, ["light", "pro"], 10000, 0, 0, false))); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid space nickname rejected in login reply: " + nickname.Length);
        }
        foreach (var address in new[] { "http://127.0.0.1:5284/", "http://localhost:5284/", "http://[::1]:5284/", "https://111.229.103.70/", "https://nuxusaurora.cn/" })
        {
            var path = Path.Combine(root, "profile-" + checks.Count);
            GatewaySettings.Save(path, GatewaySettings.Create(address, token, "fixture", expiry));
            var original = File.ReadAllBytes(Path.Combine(path, "gateway.json"));
            for (var restart = 0; restart < 2; restart++)
            {
                var restored = GatewaySettings.Load(path)!;
                Check(restored.Endpoint == GatewaySettings.PublishedEndpoint && restored.Token == token &&
                    restored.Username == "fixture" && restored.SessionExpiresAt == expiry,
                    "restart preserves session and resolves official endpoint: " + address);
            }
            Check(original.SequenceEqual(File.ReadAllBytes(Path.Combine(path, "gateway.json"))), "loading never rewrites protected profile: " + address);
        }
        foreach (var address in new[] { "http://localhost:5285/", "http://127.0.0.1:5284/custom/", "https://custom.invalid/", "https://111.229.103.70/custom/", "https://111.229.103.70:444/" })
        {
            var path = Path.Combine(root, "custom-" + checks.Count);
            GatewaySettings.Save(path, GatewaySettings.Create(address, token, "fixture", expiry));
            Check(GatewaySettings.Load(path)!.Endpoint.AbsoluteUri == address, "custom endpoint preserved: " + address);
        }
        var expiredPath = Path.Combine(root, "expired");
        GatewaySettings.Save(expiredPath, GatewaySettings.Create("http://127.0.0.1:5284/", token, "fixture", expiry.AddDays(-30)));
        Check(GatewaySettings.Load(expiredPath)!.SessionExpiresAt < DateTimeOffset.UtcNow, "migration never extends expired session");
        var keyPath = Path.Combine(root, "key");
        var key = ApiKeyProtocol.Prefix + new string('k', 43);
        GatewaySettings.Save(keyPath, GatewaySettings.Create("https://111.229.103.70/", key));
        Check(GatewaySettings.Load(keyPath) is { Username: null, SessionExpiresAt: null } saved && saved.Token == key &&
            saved.Endpoint == GatewaySettings.PublishedEndpoint, "API key survives official endpoint migration");
        foreach (var (code, expected) in new[] { ("login_failed", "重新连接"), ("space_identity", "重新连接"), ("space_unavailable", "稍后重试"), ("unknown", "未返回可执行计划") })
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                new GatewayStreamEvent("error", Error: new(code, "PRIVATE SERVER DETAILS")), GatewayStreaming.Options) + "\n"));
            try { await GatewayStreaming.ReadAsync(stream, null, default); throw new Exception("Expected stream error"); }
            catch (InvalidOperationException error)
            { Check(error.Message.Contains(expected) && !error.Message.Contains("PRIVATE"), "stream error classification: " + code); }
        }
        File.WriteAllText(Path.Combine(root, "login-retention.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }, JsonData.Options));
    }
}
