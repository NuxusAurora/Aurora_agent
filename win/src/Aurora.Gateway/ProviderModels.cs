using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aurora.Gateway;

internal sealed record ProviderModelLimits(long ContextWindow, long MaxOutputTokens);
public sealed record ProviderModelEntry(string Id, long? ContextWindow, long? MaxOutputTokens);

// Reads /models metadata. Explicit administrator limits cover APIs without limit metadata.
public sealed class ProviderModels(HttpClient http) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1);
    private (string Identity, DateTimeOffset Until, ProviderModelEntry[] Models)? _cache;
    internal async Task<ProviderModelLimits> GetAsync(ProviderConnection connection, CancellationToken cancellation)
    {
        if (connection.ContextWindow is { } context && connection.MaxOutputTokens is { } maximum) return new(context, maximum);
        var models = await ListAsync(connection, cancellation);
        var model = models.SingleOrDefault(m => m.Id == connection.Model);
        return model?.ContextWindow is { } window && model.MaxOutputTokens is { } output ? new(window, output) :
            throw new GatewayFailure(503, "model_metadata_unavailable", "供应商未提供模型规格，请在后台填写上下文与最大输出 Token。");
    }
    public async Task<ProviderModelEntry[]> ListAsync(ProviderConnection connection, CancellationToken cancellation)
    {
        if (connection.Key is null) throw new GatewayFailure(503, "provider_not_configured", "请先填写 API 密钥。");
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(connection.Upstream + "\n" + connection.Key)));
        await _gate.WaitAsync(cancellation);
        try
        {
            if (_cache is not { } cache || cache.Identity != identity || cache.Until <= DateTimeOffset.UtcNow)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(connection.Upstream), "models"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Key);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode) throw new GatewayFailure(503, "model_metadata_unavailable", "无法读取模型列表，请检查 API 地址和密钥。");
                await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
                using var document = await JsonDocument.ParseAsync(input, cancellationToken: timeout.Token);
                var models = new Dictionary<string, ProviderModelEntry>(StringComparer.Ordinal);
                foreach (var entry in document.RootElement.GetProperty("data").EnumerateArray())
                {
                    if (!entry.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 and <= 200 } name) continue;
                    long? window = null, output = null;
                    if (entry.TryGetProperty("context_window", out var context) && context.TryGetInt64(out var w) && w > 0 &&
                        entry.TryGetProperty("max_output_tokens", out var maximum) && maximum.TryGetInt64(out var m) && m > 0 && m <= w)
                    { window = w; output = m; }
                    models[name] = new(name, window, output);
                }
                _cache = (identity, DateTimeOffset.UtcNow.AddMinutes(5), models.Values.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray());
            }
            return _cache.Value.Models.ToArray();
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new GatewayFailure(504, "model_metadata_timeout", "读取模型列表超时。"); }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException)
        { throw new GatewayFailure(503, "model_metadata_unavailable", "模型列表格式无效或服务不可用。"); }
        finally { _gate.Release(); }
    }
    public void Dispose() => _gate.Dispose();
}
