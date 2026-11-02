using System.Net.Http.Json;
using System.Text.Json;
using ClearDesk.Core;

namespace Aurora.Gateway;

// The portal is the sole password and role authority. No password/hash is cached here.
public sealed class SpaceIdentityAuthority(HttpClient http, string secret) : IDisposable
{
    public void Dispose() => http.Dispose();
    public sealed record Snapshot(string Subject, string Version, string Username, bool Administrator, long Sequence = 0);
    public Snapshot Read(string subject, string? password = null)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:8787/api/v1/internal/aurora/identity");
            request.Headers.Add("X-Aurora-Portal-Bridge", secret);
            request.Headers.Add("Origin", "https://nuxusaurora.cn");
            request.Content = JsonContent.Create(new { subject, password });
            using var response = http.Send(request);
            if ((int)response.StatusCode == 429) throw new GatewayFailure(429, "space_rate", "密码尝试过多，请稍后重试。");
            if ((int)response.StatusCode >= 500) throw new GatewayFailure(503, "space_unavailable", "空间账号服务暂不可用。");
            if (!response.IsSuccessStatusCode) throw new GatewayFailure(401, "space_identity", "请使用Aurora空间账号重新登录或检查密码。");
            var value = JsonSerializer.Deserialize<Snapshot>(response.Content.ReadAsStream(), JsonData.Options);
            if (value is null || value.Subject != subject || value.Version.Length != 64 || value.Sequence < 0 ||
                value.Username.Length is < 1 or > 40 || value.Username.Any(char.IsControl)) throw new InvalidDataException();
            return value;
        }
        catch (GatewayFailure) { throw; }
        catch { throw new GatewayFailure(503, "space_unavailable", "空间账号服务暂不可用。"); }
    }
}
