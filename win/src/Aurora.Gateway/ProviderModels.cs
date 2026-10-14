using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aurora.Gateway;

internal sealed record ProviderModelLimits(long ContextWindow, long MaxOutputTokens);

// Model-owned limits are discovered through the official metadata API, never guessed by the client.
internal sealed class ProviderModels(HttpClient http, Uri upstream) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1);
    private (string Key, DateTimeOffset Until, Dictionary<string, ProviderModelLimits> Models)? _cache;
    public async Task<ProviderModelLimits> GetAsync(string model, string key, CancellationToken cancellation)
    {
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        await _gate.WaitAsync(cancellation);
        try
        {
            if (_cache is not { } cache || cache.Key != identity || cache.Until <= DateTimeOffset.UtcNow)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(upstream, "models"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode) throw new GatewayFailure(503, "model_metadata_unavailable", "无法读取当前模型规格，未发起付费请求。");
                await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
                using var document = await JsonDocument.ParseAsync(input, cancellationToken: timeout.Token);
                var models = new Dictionary<string, ProviderModelLimits>(StringComparer.Ordinal);
                foreach (var entry in document.RootElement.GetProperty("data").EnumerateArray())
                {
                    if (entry.TryGetProperty("id", out var id) && id.GetString() is { } name &&
                        entry.TryGetProperty("context_window", out var context) && context.TryGetInt64(out var window) && window > 0 &&
                        entry.TryGetProperty("max_output_tokens", out var output) && output.TryGetInt64(out var maximum) && maximum > 0 && maximum <= window)
                        models[name] = new(window, maximum);
                }
                _cache = (identity, DateTimeOffset.UtcNow.AddMinutes(5), models);
            }
            return _cache.Value.Models.TryGetValue(model, out var limits) ? limits :
                throw new GatewayFailure(503, "model_metadata_unavailable", "供应商未提供当前模型的上下文与输出规格，未发起付费请求。");
        }
        finally { _gate.Release(); }
    }
    public void Dispose() => _gate.Dispose();
}
