using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClearDesk.GatewayProtocol;

namespace Aurora.Tools;

internal static partial class WebTool
{
    internal static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        ConnectCallback = async (context, cancellation) =>
        {
            // Validate again at connection time and connect to that exact IP.
            // This prevents DNS rebinding between URL preflight and HTTP send.
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellation);
            if (addresses.Length == 0) throw new HttpRequestException("网页域名没有可用地址。");
            if (addresses.Any(IsPrivate)) throw new UnauthorizedAccessException("网页连接不允许内网或本机地址。");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try { await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellation); return new NetworkStream(socket, true); }
            catch { socket.Dispose(); throw; }
        }
    };
    internal static Uri Url(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) throw new ArgumentException("网页地址格式无效，请使用完整HTTP/HTTPS地址。");
        if (uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0 || uri.IsLoopback || !uri.IsDefaultPort)
            throw new UnauthorizedAccessException("网页工具只接受无凭据、默认端口的公共HTTP/HTTPS地址。");
        return uri;
    }
    internal static async Task<string> FetchAsync(HttpClient http, string value, CancellationToken cancellation)
    {
        var uri = await PublicUrlAsync(value, cancellation);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("Aurora/1.0");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode) throw new IOException($"网页返回HTTP {(int)response.StatusCode}；未跟随跳转。");
        var media = response.Content.Headers.ContentType?.MediaType;
        if (media is not ("text/html" or "text/plain" or "application/json" or "application/xhtml+xml")) throw new IOException("网页工具不读取此类型的内容。");
        var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 1_048_576, cancellation);
        var charset = response.Content.Headers.ContentType?.CharSet?.Trim('"') ?? "utf-8";
        var text = Encoding.GetEncoding(charset).GetString(bytes);
        if (media is "text/html" or "application/xhtml+xml")
        { text = ActiveContent().Replace(text, " "); text = Tags().Replace(text, " "); text = WebUtility.HtmlDecode(text); }
        text = Whitespace().Replace(text, " ").Trim();
        var original = text.Length; text = text[..Math.Min(2000, text.Length)];
        return JsonSerializer.Serialize(new { url = uri.AbsoluteUri, status = (int)response.StatusCode, text, truncated = text.Length != original, untrusted_content = true });
    }
    internal static async Task<Uri> PublicUrlAsync(string value, CancellationToken cancellation)
    {
        var uri = Url(value);
        var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancellation);
        if (addresses.Length == 0) throw new HttpRequestException("网页域名没有可用地址。");
        if (addresses.Any(IsPrivate)) throw new UnauthorizedAccessException("网页工具不访问内网或本机地址。");
        return uri;
    }
    private static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 16) return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (bytes[0] & 0xfe) == 0xfc || address.Equals(IPAddress.IPv6Any);
        return bytes[0] is 0 or 10 or 127 || bytes[0] >= 224 || bytes[0] == 169 && bytes[1] == 254 ||
            bytes[0] == 172 && bytes[1] is >= 16 and <= 31 || bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] is >= 64 and <= 127;
    }
    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)] private static partial Regex ActiveContent();
    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline, 1000)] private static partial Regex Tags();
    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)] private static partial Regex Whitespace();
}
