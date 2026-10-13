using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed class GatewayEngine(HttpClient http, GatewayOptions options, TokenLedger ledger, ProviderSettings? provider = null) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(8);
    private readonly ProviderSettings _provider = provider ?? new(options);
    public async Task<GatewayReply> PlanAsync(string token, GatewayRequest request, CancellationToken cancellation)
    {
        ledger.Inspect(token);
        GatewayValidation.Request(request);
        var settings = _provider.Snapshot();
        if (string.IsNullOrWhiteSpace(settings.Key)) throw new GatewayFailure(503, "provider_not_configured", "服务端尚未配置DeepSeek密钥。");
        var model = request.Variant == "pro" ? settings.ProModel : settings.LightModel;
        if (!await _slots.WaitAsync(0, cancellation)) throw new GatewayFailure(429, "busy", "网关当前请求已满。");
        Reservation? reservation = null;
        long? usage = 0;
        long? inputUsage = null, outputUsage = null;
        var outcome = "failed";
        try
        {
            var system = GatewayPrompt.System(request.DockItemIds);
            var user = GatewayPrompt.User(request);
            // Byte count is a conservative input bound, including JSON/schema/context;
            // leave extra headroom for provider message framing. No client-supplied usage.
            var maximum = checked(Encoding.UTF8.GetByteCount(system) + Encoding.UTF8.GetByteCount(user) + 1024L + options.MaxOutputTokens);
            reservation = ledger.Reserve(token, request.Variant, maximum);
            cancellation.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Upstream, "chat/completions"));
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key);
            message.Content = JsonContent.Create(new
            {
                model,
                messages = new[] { new { role = "system", content = system }, new { role = "user", content = user } },
                response_format = new { type = "json_object" }, thinking = new { type = "disabled" },
                max_tokens = options.MaxOutputTokens, stream = false
            });
            // Once send begins, failures may still have been billed by the provider.
            usage = null;
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new GatewayFailure(502, "upstream_failed", "DeepSeek请求失败，请检查服务端账户、密钥或模型配置。");
            var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 262144, timeout.Token);
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (!root.TryGetProperty("usage", out var meter) || !meter.TryGetProperty("prompt_tokens", out var input) ||
                !input.TryGetInt64(out var inputTokens) || inputTokens < 0 || !meter.TryGetProperty("completion_tokens", out var output) ||
                !output.TryGetInt64(out var outputTokens) || outputTokens < 0 || !meter.TryGetProperty("total_tokens", out var total) ||
                !total.TryGetInt64(out var totalTokens) || totalTokens < 0 || totalTokens > 2_000_000 || totalTokens != inputTokens + outputTokens)
                throw new GatewayFailure(502, "invalid_usage", "AI返回的用量无效，未返回可执行计划。");
            usage = totalTokens;
            inputUsage = inputTokens; outputUsage = outputTokens;
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1 ||
                !choices[0].TryGetProperty("finish_reason", out var finish) || finish.GetString() != "stop" ||
                !choices[0].TryGetProperty("message", out var answer) || !answer.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new GatewayFailure(502, "incomplete_plan", "AI回复不完整，未返回可执行计划。");
            var plan = GatewayValidation.Plan(content.GetString()!);
            timeout.Token.ThrowIfCancellationRequested();
            outcome = "success"; return new(plan, totalTokens);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { outcome = "timeout"; throw new GatewayFailure(504, "upstream_timeout", "AI服务超时，未返回可执行计划。"); }
        catch (OperationCanceledException) { outcome = "cancelled"; throw; }
        catch (GatewayFailure failure) { outcome = failure.Code; throw; }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException or InvalidOperationException or OverflowException)
        { throw new GatewayFailure(502, "invalid_response", "AI服务未返回有效计划，请稍后重试。"); }
        finally
        {
            try { if (reservation is not null) ledger.Settle(reservation, usage, new(request.Variant, model, outcome, inputUsage, outputUsage)); }
            finally { _slots.Release(); }
        }
    }
    public void Dispose() => _slots.Dispose();
}
