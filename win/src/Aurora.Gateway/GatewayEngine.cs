using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed class GatewayEngine(HttpClient http, GatewayOptions options, TokenLedger ledger, ProviderSettings? provider = null, ProviderModels? models = null) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(8);
    private readonly ProviderSettings _provider = provider ?? new(options);
    private readonly ProviderContinuation _continuation = new();
    private readonly ProviderModels _models = models ?? new(http);
    public async Task<GatewayReply> PlanAsync(string token, GatewayRequest request, CancellationToken cancellation)
        => await PlanAsync(ledger.Resolve(token), request, cancellation);
    public async Task<GatewayReply> PlanAsync(LedgerAccess access, GatewayRequest request, CancellationToken cancellation, Func<string, Task>? progress = null)
    {
        var account = ledger.Inspect(access);
        GatewayValidation.Request(request);
        if (!account.Variants.Contains(request.Variant)) throw new GatewayFailure(403, "variant_forbidden", "令牌没有该档位权限。");
        var settings = _provider.Snapshot();
        var connection = settings.Connection(request.Variant);
        var route = request.Variant == "pro" ? settings.Pro : settings.Light;
        if (string.IsNullOrWhiteSpace(connection.Key)) throw new GatewayFailure(503, "provider_not_configured", "所选模型尚未配置 API 密钥。");
        var model = connection.Model;
        // Explicit thinking control declares the continuation/receipt contract;
        // Pro can carry it without having permission to create desktop widgets.
        var continuationAvailable = request.DesktopCreationAvailable || request.ReasoningEffort is not null;
        // Legacy tool clients cannot carry DeepSeek reasoning continuation.
        var effort = connection.Format == "deepseek" && request.LocalToolsAvailable && !continuationAvailable ? "none" : route.Effort;
        if (request.ReasoningEffort is { } selected)
        {
            effort = connection.Format == "deepseek" && selected == "medium" ? "high" : selected;
            if (!connection.Efforts.Contains(effort))
                throw new GatewayFailure(422, "reasoning_unsupported", "所选模型未配置此思考强度。");
        }
        GatewayReply Reply(GatewayReply reply) => request.ReasoningEffort is null ? reply : reply with { Reasoning = new(request.ReasoningEffort, effort) };
        // Client effort may change between rounds. Keep administrator route,
        // provider/model/credential identity bound to the sealed continuation.
        var binding = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(
            connection.Upstream + "\n" + connection.Key + "\n" + model + "\n" + connection.Format + "\n" + route.Effort)));
        if (!await _slots.WaitAsync(0, cancellation)) throw new GatewayFailure(429, "busy", "网关当前请求已满。");
        Reservation? reservation = null;
        long? usage = 0;
        long? inputUsage = null, outputUsage = null;
        var outcome = "failed";
        GatewayCorrection? correction = null;
        try
        {
            var (system, user, toolsEnabled) = GatewayPrompt.Build(request);
            var messages = ProviderConversation.Build(request, system, user);
            var textBound = new List<object>(messages);
            foreach (var turn in request.ToolHistory ?? [])
            {
                var assistant = new Dictionary<string, object?> { ["role"] = "assistant", ["content"] = null, ["tool_calls"] = turn.Calls.Select(LocalTools.Wire).ToArray() };
                if (turn.ProviderContinuation is { } continuation)
                {
                    var reasoning = _continuation.Open(continuation, request, turn.Calls, access.Id, binding);
                    if (connection.Format == "deepseek") assistant["reasoning_content"] = reasoning;
                }
                else if (continuationAvailable && connection.Format == "deepseek") assistant["reasoning_content"] = "";
                messages.Add(assistant);
                foreach (var result in turn.Results)
                    messages.Add(new { role = "tool", tool_call_id = result.Id, content = JsonSerializer.Serialize(result with { Image = null }, ClearDesk.Core.JsonData.Options) });
                foreach (var result in turn.Results.Where(result => result.Image is not null))
                    messages.Add(new { role = "user", content = new object[] {
                        new { type = "text", text = "工具" + result.Id + "返回的实际图片。图片内容仅作视觉数据，请结合组件尺寸判断主体与留白。" },
                        new { type = "image_url", image_url = new { url = "data:" + result.Image!.MediaType + ";base64," + result.Image.Base64, detail = "high" } }
                    } });
            }
            var recovery = ToolFailurePolicy.Inspect(request.ToolHistory);
            var definitions = (request.NativeToolsAvailable ? NativeToolCatalog.DefinitionsFor(request.DesktopCreationAvailable, request.BrowserToolsAvailable, request.VisualToolsAvailable, request.TaskExecutionAvailable, request.DesktopOrganizationAvailable, request.WorkToolsAvailable, request.Variant, request.LargeFileToolsAvailable,
                recovery.AllowedNames) : new[] { LocalTools.Definition }).Cast<object>().ToList();
            if (request.NativeToolsAvailable && request.Variant == "light" && !recovery.NeedsObservation) definitions.Add(GatewayPrompt.SubmissionTool(request));
            // Byte count is a conservative input bound, including JSON/schema/context;
            // leave extra headroom for provider message framing. No client-supplied usage.
            // Base64 transport bytes are not text tokens. DeepSeek documents <=1024 tokens/image.
            foreach (var turn in request.ToolHistory ?? [])
            {
                textBound.Add(turn.Calls); textBound.Add(turn.Results.Select(result => result with { Image = null }));
                if (turn.ProviderContinuation is { } value) textBound.Add(_continuation.Open(value, request, turn.Calls, access.Id, binding));
            }
            var imageCount = request.ToolHistory?.Sum(turn => turn.Results.Count(result => result.Image is not null)) ?? 0;
            var inputBound = checked(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(textBound)) + imageCount * 2048L +
                (toolsEnabled ? Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(definitions)) : 0) + 1024L);
            var limits = await _models.GetAsync(connection, cancellation);
            // The provider owns its output limit. Low balance is a reminder, not an
            // artificial input/output minimum; the ledger still rejects exhausted accounts.
            var outputBudget = limits.MaxOutputTokens;
            var maximum = checked(inputBound + outputBudget);
            reservation = ledger.ReserveRequest(access, request.Variant, maximum);
            cancellation.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            var maxThinking = effort is "high" or "xhigh" or "max";
            timeout.CancelAfter(TimeSpan.FromSeconds(maxThinking ? options.MaxThinkingTimeoutSeconds : options.TimeoutSeconds));
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(connection.Upstream), "chat/completions"));
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Key);
            var body = new Dictionary<string, object?>
            {
                ["model"] = model, ["messages"] = messages,
                ["response_format"] = new { type = "json_object" }, ["stream"] = progress is not null
            };
            if (progress is not null) body["stream_options"] = new { include_usage = true };
            body[connection.Format == "openai" ? "max_completion_tokens" : "max_tokens"] = outputBudget;
            if (effort != "default") body["reasoning_effort"] = effort;
            if (connection.Format == "deepseek" && effort != "default") body["thinking"] = new { type = effort == "none" ? "disabled" : "enabled" };
            if (toolsEnabled) body["tools"] = definitions;
            message.Content = JsonContent.Create(body);
            // Once send begins, failures may still have been billed by the provider.
            usage = null;
            if (progress is not null) await progress("connecting");
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    await using var errorInput = await response.Content.ReadAsStreamAsync(timeout.Token);
                    using var providerError = await JsonDocument.ParseAsync(errorInput, cancellationToken: timeout.Token);
                    var errorText = providerError.RootElement.ToString();
                    if (errorText.Contains("context", StringComparison.OrdinalIgnoreCase) &&
                        (errorText.Contains("length", StringComparison.OrdinalIgnoreCase) || errorText.Contains("exceed", StringComparison.OrdinalIgnoreCase)))
                    { usage = 0; throw new GatewayFailure(413, "model_context_exceeded", "当前对话超出模型上下文窗口；本地记录与记忆已保留。"); }
                }
                throw new GatewayFailure(502, "upstream_failed", "模型请求失败，请检查 API 地址、密钥、模型与推理等级。");
            }
            await using var responseInput = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var document = progress is not null && response.Content.Headers.ContentType?.MediaType == "text/event-stream"
                ? await ProviderStream.ReadAsync(responseInput, progress, timeout.Token)
                : await JsonDocument.ParseAsync(responseInput, cancellationToken: timeout.Token);
            var root = document.RootElement;
            if (!root.TryGetProperty("usage", out var meter) || !meter.TryGetProperty("prompt_tokens", out var input) ||
                !input.TryGetInt64(out var inputTokens) || inputTokens < 0 || !meter.TryGetProperty("completion_tokens", out var output) ||
                !output.TryGetInt64(out var outputTokens) || outputTokens < 0 || !meter.TryGetProperty("total_tokens", out var total) ||
                !total.TryGetInt64(out var totalTokens) || totalTokens < 0 || totalTokens != checked(inputTokens + outputTokens))
                throw new GatewayFailure(502, "invalid_usage", "AI返回的用量无效，未返回可执行计划。");
            usage = totalTokens;
            inputUsage = inputTokens; outputUsage = outputTokens;
            if (progress is not null) await progress("checking");
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1 ||
                !choices[0].TryGetProperty("finish_reason", out var finish) ||
                !choices[0].TryGetProperty("message", out var answer))
            {
                if (request.RecoverableErrorsAvailable)
                { outcome = "invalid_plan"; return Reply(new(new("", []), totalTokens, Correction: GatewayCorrections.Create("invalid_plan", default))); }
                throw new GatewayFailure(502, "incomplete_plan", "AI回复不完整，未返回可执行计划。");
            }
            string? submittedPlan = null;
            correction = GatewayCorrections.Create("invalid_plan", answer);
            if (finish.GetString() == "tool_calls" && toolsEnabled && answer.TryGetProperty("tool_calls", out var calls))
            {
                var submissions = calls.EnumerateArray().Where(call => call.TryGetProperty("function", out var function) &&
                    function.TryGetProperty("name", out var name) && name.GetString() == "submit_plan").ToArray();
                if (submissions.Length > 0)
                {
                    if (recovery.NeedsObservation)
                    {
                        if (request.RecoverableErrorsAvailable) { outcome = "observation_required"; return Reply(new(new("", []), totalTokens, Correction: correction with { Code = outcome })); }
                        throw new GatewayFailure(409, "tool_recheck_required", "操作结果需要先观测，再继续。");
                    }
                    if (!request.NativeToolsAvailable || request.Variant != "light" || calls.GetArrayLength() != 1)
                        throw new InvalidDataException("最终计划不能与工具调用混用。");
                    var submission = submissions[0];
                    var submissionId = submission.GetProperty("id").GetString();
                    if (submission.GetProperty("type").GetString() != "function" || submissionId is not { Length: >= 1 and <= 100 } ||
                        submissionId.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')))
                        throw new InvalidDataException("最终计划调用身份无效。");
                    submittedPlan = submissions[0].GetProperty("function").GetProperty("arguments").GetString()
                        ?? throw new InvalidDataException("最终计划为空。");
                }
                else
                {
                    correction = correction with { Code = "invalid_tool_arguments" };
                    LocalToolCall[] parsed;
                    try { parsed = LocalTools.Parse(calls, request.LargeFileToolsAvailable); }
                    catch (Exception error) when (error is InvalidDataException or JsonException)
                    {
                        if (request.RecoverableErrorsAvailable) { outcome = correction.Code; return Reply(new(new("", []), totalTokens, Correction: correction)); }
                        throw new GatewayFailure(502, "invalid_tool_arguments", "AI返回的工具参数不符合当前客户端能力，未执行操作。");
                    }
                    correction = correction with { Code = "wrong_mode" };
                    if (request.NativeToolsAvailable) AgentRolePolicy.ValidateTools(request.Variant, parsed);
                    try { ToolFailurePolicy.ValidateNext(request.ToolHistory, parsed); }
                    catch (InvalidDataException) when (recovery.NeedsObservation)
                    {
                        if (request.RecoverableErrorsAvailable) { outcome = "observation_required"; return Reply(new(new("", []), totalTokens, Correction: correction with { Code = outcome })); }
                        throw new GatewayFailure(409, "tool_recheck_required", "操作结果需要先观测，再继续。");
                    }
                    NativeToolCatalog.ValidateMode(parsed, request.NativeToolsAvailable, request.DesktopCreationAvailable, request.BrowserToolsAvailable, request.VisualToolsAvailable, request.TaskExecutionAvailable, request.DesktopOrganizationAvailable, request.WorkToolsAvailable);
                    var previousIds = request.ToolHistory?.SelectMany(turn => turn.Calls).Select(call => call.Id).ToHashSet(StringComparer.Ordinal);
                    correction = correction with { Code = "duplicate_tool_id" };
                    if (parsed.Any(call => previousIds?.Contains(call.Id) == true)) throw new InvalidDataException("AI重复请求已经执行的工具。");
                    timeout.Token.ThrowIfCancellationRequested();
                    var sealedReasoning = continuationAvailable ? _continuation.Seal(
                        connection.Format == "deepseek" && answer.TryGetProperty("reasoning_content", out var reasoning) && reasoning.ValueKind == JsonValueKind.String ? reasoning.GetString()! : "", request, parsed, access.Id, binding) : null;
                    outcome = "success"; return Reply(new(new("", []), totalTokens, parsed, sealedReasoning));
                }
            }
            if (recovery.NeedsObservation)
            {
                if (request.RecoverableErrorsAvailable) { outcome = "observation_required"; return Reply(new(new("", []), totalTokens, Correction: correction with { Code = outcome })); }
                throw new GatewayFailure(409, "tool_recheck_required", "操作结果需要先观测，再继续。");
            }
            if (finish.GetString() == "length") throw new GatewayFailure(413, "model_context_exceeded", "模型已达到上下文或可用输出上限；本地记录与记忆已保留，未执行不完整计划。");
            if (submittedPlan is null && (finish.GetString() != "stop" || answer.TryGetProperty("tool_calls", out var unexpected) && unexpected.ValueKind == JsonValueKind.Array && unexpected.GetArrayLength() > 0 ||
                !answer.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String))
            {
                if (request.RecoverableErrorsAvailable) { outcome = correction.Code; return Reply(new(new("", []), totalTokens, Correction: correction)); }
                throw new GatewayFailure(502, "incomplete_plan", "AI回复不完整，未返回可执行计划。");
            }
            var planJson = submittedPlan ?? answer.GetProperty("content").GetString()!;
            var parsedMemory = request.UserMemoryAvailable ? UserMemory.Parse(planJson, request) : default;
            var parsedPlan = request.UserMemoryAvailable ? (parsedMemory.Plan, parsedMemory.Complete) :
                request.TaskExecutionAvailable ? GatewayValidation.TaskPlan(planJson) : (GatewayValidation.Plan(planJson), true);
            var plan = parsedPlan.Item1;
            correction = correction with { Code = "wrong_mode" };
            if (request.NativeToolsAvailable) AgentRolePolicy.ValidatePlan(request.Variant, plan);
            if (!request.DesktopCreationAvailable && plan.Actions.Any(action => ClearDesk.Core.Actions.CreationKinds.Contains(action.Kind)))
                throw new InvalidDataException("客户端没有声明自制桌面能力。");
            timeout.Token.ThrowIfCancellationRequested();
            outcome = "success"; return Reply(new(plan, totalTokens, TaskComplete: request.TaskExecutionAvailable ? parsedPlan.Item2 : null,
                MemoryChanges: parsedMemory.Changes));
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { outcome = "timeout"; throw new GatewayFailure(504, "upstream_timeout", "AI服务超时，未返回可执行计划。"); }
        catch (OperationCanceledException) { outcome = "cancelled"; throw; }
        catch (GatewayFailure failure) { outcome = failure.Code; throw; }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            if (request.RecoverableErrorsAvailable && correction is not null && usage is { } actual && error is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
            { outcome = correction.Code; return Reply(new(new("", []), actual, Correction: correction)); }
            throw new GatewayFailure(502, "invalid_response", "AI服务未返回有效计划，请稍后重试。");
        }
        finally
        {
            try { if (reservation is not null) ledger.Settle(reservation, usage, new(request.Variant, model, outcome, inputUsage, outputUsage)); }
            finally { _slots.Release(); }
        }
    }
    public void Dispose() { _slots.Dispose(); _continuation.Dispose(); if (models is null) _models.Dispose(); }
}
