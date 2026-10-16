using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

public sealed record GatewaySettings(Uri Endpoint, string Token, string? Username = null, DateTimeOffset? SessionExpiresAt = null)
{
    internal static readonly Uri PublishedEndpoint = new("https://nuxusaurora.cn/");
    // Older official clients persisted the SSH tunnel or the IP HTTPS entry.
    // Resolve only those exact roots; never redirect arbitrary custom gateways.
    private static Uri RestoreEndpoint(Uri endpoint)
    {
        if (endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.UserInfo.Length != 0)
            return endpoint;
        var oldTunnel = endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && endpoint.Port == 5284 &&
            endpoint.Host is "127.0.0.1" or "localhost" or "[::1]";
        var oldPublic = endpoint.Scheme == Uri.UriSchemeHttps && endpoint.Host == "111.229.103.70" && endpoint.IsDefaultPort;
        return oldTunnel || oldPublic ? PublishedEndpoint : endpoint;
    }
    private sealed record Stored(string Endpoint, string? ProtectedToken = null, string? Username = null, DateTimeOffset? SessionExpiresAt = null);
    public override string ToString() => $"Aurora连接：{Endpoint}（令牌已隐藏）";
    public static GatewaySettings Create(string endpoint, string token, string? username = null, DateTimeOffset? expiresAt = null)
    {
        token = token.Trim();
        if (!AccountProtocol.IsLegacyToken(token) && !AccountProtocol.IsSession(token) && !ApiKeyProtocol.IsKey(token)) throw new ArgumentException("登录凭据或 API key无效。");
        if (username is not null) username = AccountProtocol.DisplayName(username);
        if (AccountProtocol.IsSession(token) && (username is null || expiresAt is null)) throw new ArgumentException("账号登录信息不完整。");
        return new(GatewayValidation.Endpoint(endpoint.Trim()), token, username, expiresAt);
    }

    // Endpoint and DPAPI ciphertext commit together. Legacy script files still load.
    public static void Save(string dataRoot, GatewaySettings? settings)
    {
        var path = Path.Combine(dataRoot, "gateway.json");
        if (settings is null) { File.Delete(path); return; }
        settings = Create(settings.Endpoint.AbsoluteUri, settings.Token, settings.Username, settings.SessionExpiresAt);
        var bytes = Encoding.UTF8.GetBytes(settings.Token);
        byte[] encrypted;
        try { encrypted = Transform(bytes, false); }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
        var payload = JsonSerializer.SerializeToUtf8Bytes(new Stored(settings.Endpoint.AbsoluteUri, Convert.ToBase64String(encrypted), settings.Username, settings.SessionExpiresAt), JsonData.Options);
        if (payload.Length > 4096) throw new ArgumentException("服务器地址过长，请向管理员确认连接地址。");
        Directory.CreateDirectory(dataRoot);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(payload);
                file.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public static GatewaySettings? Load(string dataRoot)
    {
        var path = Path.Combine(dataRoot, "gateway.json");
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException();
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllBytes(path), JsonData.Options) ?? throw new InvalidDataException();
            var endpoint = RestoreEndpoint(GatewayValidation.Endpoint(stored.Endpoint));
            byte[] encrypted;
            if (stored.ProtectedToken is { } protectedToken) encrypted = Convert.FromBase64String(protectedToken);
            else
            {
                var keyPath = Path.Combine(dataRoot, "gateway-token.bin");
                if (new FileInfo(keyPath).Length > 4096) throw new InvalidDataException();
                encrypted = File.ReadAllBytes(keyPath);
            }
            var bytes = Transform(encrypted, true);
            try
            {
                var token = Encoding.UTF8.GetString(bytes);
                return Create(endpoint.AbsoluteUri, token, stored.Username, stored.SessionExpiresAt);
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or FormatException)
        { throw new InvalidOperationException("Aurora连接配置无法读取，请打开「登录」重新连接。"); }
    }
    private static byte[] Transform(byte[] data, bool decrypt)
    {
        var input = new Blob { Length = data.Length, Data = Marshal.AllocHGlobal(data.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            var success = decrypt
                ? CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success) throw new InvalidOperationException("本机令牌无法加密或解密。");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            for (var i = 0; i < input.Length; i++) Marshal.WriteByte(input.Data, i, 0);
            Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero)
            {
                for (var i = 0; i < output.Length; i++) Marshal.WriteByte(output.Data, i, 0);
                LocalFree(output.Data);
            }
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}
