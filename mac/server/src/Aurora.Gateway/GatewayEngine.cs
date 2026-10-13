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
        => await PlanAsync(ledger.Resolve(token), request, cancellation);
    public async Task<GatewayReply> PlanAsync(LedgerAccess access, GatewayRequest request, CancellationToken cancellation)
    {
        ledger.Inspect(access);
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
            var system = GatewayPrompt.System(request.DockItemIds, request.LocalToolsAvailable, request.NativeToolsAvailable);
            var user = GatewayPrompt.User(request with { ToolHistory = null });
            var messages = new List<object> { new { role = "system", content = system }, new { role = "user", content = user } };
            foreach (var turn in request.ToolHistory ?? [])
            {
                messages.Add(new { role = "assistant", content = (string?)null, tool_calls = turn.Calls.Select(LocalTools.Wire).ToArray() });
                foreach (var result in turn.Results)
                    messages.Add(new { role = "tool", tool_call_id = result.Id, content = JsonSerializer.Serialize(result, ClearDesk.Core.JsonData.Options) });
            }
            var toolsEnabled = request.LocalToolsAvailable && (request.ToolHistory?.Length ?? 0) < LocalTools.MaximumTurns &&
                !(request.ToolHistory?.Any(turn => turn.Results.Any(result => !result.Success)) ?? false);
            var definitions = request.NativeToolsAvailable ? NativeToolCatalog.Definitions : new[] { LocalTools.Definition };
            // Byte count is a conservative input bound, including JSON/schema/context;
            // leave extra headroom for provider message framing. No client-supplied usage.
            var maximum = checked(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(messages)) +
                (toolsEnabled ? Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(definitions)) : 0) + 1024L + options.MaxOutputTokens);
            reservation = ledger.Reserve(access, request.Variant, maximum);
            cancellation.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Upstream, "chat/completions"));
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key);
            var body = new Dictionary<string, object?>
            {
                ["model"] = model, ["messages"] = messages,
                ["response_format"] = new { type = "json_object" }, ["thinking"] = new { type = "disabled" },
                ["max_tokens"] = options.MaxOutputTokens, ["stream"] = false
            };
            if (toolsEnabled) body["tools"] = definitions;
            message.Content = JsonContent.Create(body);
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
                !choices[0].TryGetProperty("finish_reason", out var finish) ||
                !choices[0].TryGetProperty("message", out var answer))
                throw new GatewayFailure(502, "incomplete_plan", "AI回复不完整，未返回可执行计划。");
            if (finish.GetString() == "tool_calls" && toolsEnabled && answer.TryGetProperty("tool_calls", out var calls))
            {
                var parsed = LocalTools.Parse(calls);
                NativeToolCatalog.ValidateMode(parsed, request.NativeToolsAvailable);
                var previousIds = request.ToolHistory?.SelectMany(turn => turn.Calls).Select(call => call.Id).ToHashSet(StringComparer.Ordinal);
                if (parsed.Any(call => previousIds?.Contains(call.Id) == true)) throw new InvalidDataException("AI重复请求已经执行的工具。");
                timeout.Token.ThrowIfCancellationRequested();
                outcome = "success"; return new(new("", []), totalTokens, parsed);
            }
            if (finish.GetString() != "stop" || answer.TryGetProperty("tool_calls", out var unexpected) && unexpected.ValueKind == JsonValueKind.Array && unexpected.GetArrayLength() > 0 ||
                !answer.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new GatewayFailure(502, "incomplete_plan", "AI回复不完整，未返回可执行计划。");
            var plan = GatewayValidation.Plan(content.GetString()!);
            timeout.Token.ThrowIfCancellationRequested();
            outcome = "success"; return new(plan, totalTokens);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { outcome = "timeout"; throw new GatewayFailure(504, "upstream_timeout", "AI服务超时，未返回可执行计划。"); }
        catch (OperationCanceledException) { outcome = "cancelled"; throw; }
        catch (GatewayFailure failure) { outcome = failure.Code; throw; }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException or InvalidOperationException or OverflowException or KeyNotFoundException)
        { throw new GatewayFailure(502, "invalid_response", "AI服务未返回有效计划，请稍后重试。"); }
        finally
        {
            try { if (reservation is not null) ledger.Settle(reservation, usage, new(request.Variant, model, outcome, inputUsage, outputUsage)); }
            finally { _slots.Release(); }
        }
    }
    public void Dispose() => _slots.Dispose();
}
