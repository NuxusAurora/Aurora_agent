using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

// Opaque, per-process tool continuation. Never stored in conversation history or shown in UI.
internal sealed class ProviderContinuation : IDisposable
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private static byte[] Binding(GatewayRequest request, LocalToolCall[] calls, string owner) => Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new { owner, request.Request, request.Variant, request.State.Revision, calls }));
    public string Seal(string reasoning, GatewayRequest request, LocalToolCall[] calls, string owner)
    {
        var clear = Encoding.UTF8.GetBytes(reasoning);
        if (clear.Length > 70000) throw new InvalidDataException("模型工具续接信息超出限制。");
        var bytes = new byte[12 + 16 + clear.Length]; RandomNumberGenerator.Fill(bytes.AsSpan(0, 12));
        try { using var cipher = new AesGcm(_key, 16); cipher.Encrypt(bytes.AsSpan(0, 12), clear, bytes.AsSpan(28), bytes.AsSpan(12, 16), Binding(request, calls, owner)); }
        finally { CryptographicOperations.ZeroMemory(clear); }
        return Convert.ToBase64String(bytes);
    }
    public string Open(string value, GatewayRequest request, LocalToolCall[] calls, string owner)
    {
        try
        {
            var bytes = Convert.FromBase64String(value);
            if (bytes.Length is < 28 or > 70028) throw new CryptographicException();
            var clear = new byte[bytes.Length - 28];
            try { using var cipher = new AesGcm(_key, 16); cipher.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), clear, Binding(request, calls, owner)); return Encoding.UTF8.GetString(clear); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (Exception error) when (error is FormatException or CryptographicException)
        { throw new GatewayFailure(400, "invalid_continuation", "工具续接已失效，请重新发起请求。"); }
    }
    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}
