using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

public sealed record GatewaySettings(Uri Endpoint, string Token)
{
    private sealed record Stored(string Endpoint);
    public static GatewaySettings? Load(string dataRoot)
    {
        var path = Path.Combine(dataRoot, "gateway.json");
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException();
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllBytes(path), JsonData.Options) ?? throw new InvalidDataException();
            var endpoint = GatewayValidation.Endpoint(stored.Endpoint);
            var keyPath = Path.Combine(dataRoot, "gateway-token.bin");
            if (new FileInfo(keyPath).Length > 4096) throw new InvalidDataException();
            var bytes = Unprotect(File.ReadAllBytes(keyPath));
            try
            {
                var token = Encoding.UTF8.GetString(bytes);
                if (token.Length != 50 || !token.StartsWith("aurora_", StringComparison.Ordinal)) throw new InvalidDataException();
                return new(endpoint, token);
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        { throw new InvalidOperationException("Aurora网关配置无法读取，请用配置脚本重新设置地址和本机令牌。"); }
    }
    private static byte[] Unprotect(byte[] encrypted)
    {
        var input = new Blob { Length = encrypted.Length, Data = Marshal.AllocHGlobal(encrypted.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(encrypted, 0, input.Data, encrypted.Length);
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output))
                throw new InvalidOperationException("本机令牌无法解密。");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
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
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}
