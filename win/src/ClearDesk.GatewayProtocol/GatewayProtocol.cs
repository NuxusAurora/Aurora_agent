using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClearDesk.Core;

namespace ClearDesk.GatewayProtocol;

public sealed record GatewayRequest(string Request, string Variant, DesktopState State, ScreenArea Screen,
    string Conversation, string IconConfiguration, string LookConfiguration, string[] DockItemIds,
    bool LocalToolsAvailable = false, LocalToolTurn[]? ToolHistory = null, bool NativeToolsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool DesktopCreationAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool TaskExecutionAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BrowserToolsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool VisualToolsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool UserMemoryAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UserMemoryEntry[]? UserMemory = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Soul = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool DesktopOrganizationAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool WorkToolsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool LargeFileToolsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RecoverableErrorsAvailable = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasoningEffort = null);
public sealed record GatewayReply(ActionPlan Plan, long UsedTokens,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LocalToolCall[]? ToolCalls = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderContinuation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? TaskComplete = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UserMemoryChange[]? MemoryChanges = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GatewayCorrection? Correction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReasoningReceipt? Reasoning = null);
public sealed record ReasoningReceipt(string Requested, string Applied);
public static class ThinkingEfforts
{
    public static bool Valid(string? value) => value is "none" or "low" or "medium" or "high" or "max";
}
public sealed record GatewayError(string Code, string Message);
public sealed record IssueTokenRequest(string Label, long TokenLimit, int ValidDays, string[] Variants);
public sealed record TokenInfo(string Id, string Label, DateTimeOffset ExpiresAt, string[] Variants,
    long TokenLimit, long UsedTokens, long ReservedTokens, bool Revoked,
    [property: JsonIgnore] long ReminderThreshold = 10000);
public sealed record TokenReminderSnapshot(TokenInfo Quota, long ReminderThreshold);
public sealed record IssuedToken(string Token, TokenInfo Info);

public static class GatewayValidation
{
    public static Uri Endpoint(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("网关地址需要HTTPS；本机回环地址可使用HTTP。");
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }
    public static void Request(GatewayRequest value)
    {
        if (value is null || string.IsNullOrWhiteSpace(value.Request) ||
            value.Variant is not ("light" or "pro") || value.Conversation is null ||
            value.IconConfiguration is not { Length: <= 4096 } || value.LookConfiguration is not { Length: <= 16384 } ||
            value.DockItemIds is not { Length: <= 256 } || value.DockItemIds.Any(id => id is null || id.Length > 100) ||
            value.DockItemIds.Distinct(StringComparer.Ordinal).Count() != value.DockItemIds.Length ||
            value.State is null || value.Screen is null ||
            !double.IsFinite(value.Screen.X) || !double.IsFinite(value.Screen.Y) ||
            !double.IsFinite(value.Screen.Width) || !double.IsFinite(value.Screen.Height) ||
            value.Screen.Width is < 360 or > 65536 || value.Screen.Height is < 240 or > 65536)
            throw new ArgumentException("请求内容或档位无效，或超出长度限制。");
        Actions.ValidateStored(value.State, value.Screen);
        if (value.ReasoningEffort is not null && !ThinkingEfforts.Valid(value.ReasoningEffort))
            throw new ArgumentException("思考强度无效。");
        if (value.Soul?.Contains('\0') == true) throw new ArgumentException("人格设定含有无效字符。");
        if (value.UserMemory is not null && (!value.UserMemoryAvailable || value.UserMemory.Any(entry => entry is null ||
            !Guid.TryParseExact(entry.Id, "N", out _) || entry.Kind is not ("instruction" or "preference") || !ClearDesk.GatewayProtocol.UserMemory.IsSafeText(entry.Text)) ||
            value.UserMemory.Select(entry => entry.Id).Distinct().Count() != value.UserMemory.Length))
            throw new ArgumentException("用户记忆身份或能力无效。");
        LocalTools.ValidateHistory(value.ToolHistory, value.LargeFileToolsAvailable);
        if (!value.LocalToolsAvailable && value.ToolHistory is { Length: > 0 }) throw new ArgumentException("没有本机工具运行时。");
        if (value.NativeToolsAvailable && !value.LocalToolsAvailable) throw new ArgumentException("原生工具缺少运行时。");
        if (value.LargeFileToolsAvailable && !value.NativeToolsAvailable) throw new ArgumentException("大文本文件能力缺少原生运行时。");
        if (value.RecoverableErrorsAvailable && !value.NativeToolsAvailable) throw new ArgumentException("错误自纠正能力缺少原生运行时。");
        if (value.DesktopCreationAvailable && !value.NativeToolsAvailable) throw new ArgumentException("自制桌面能力缺少原生运行时。");
        if (value.DesktopOrganizationAvailable && !value.NativeToolsAvailable) throw new ArgumentException("整理桌面能力缺少原生运行时。");
        if ((value.BrowserToolsAvailable || value.VisualToolsAvailable) && !value.NativeToolsAvailable) throw new ArgumentException("交互工具缺少原生运行时。");
        if (!value.DesktopCreationAvailable && value.State.Widgets.Any(widget => widget.Kind == "custom")) throw new ArgumentException("客户端未声明自编组件能力。");
        if (value.WorkToolsAvailable && (!value.NativeToolsAvailable || !value.TaskExecutionAvailable || value.Variant != "pro")) throw new ArgumentException("工作能力只对Pro原生任务开放。");
        foreach (var turn in value.ToolHistory ?? []) NativeToolCatalog.ValidateMode(turn.Calls, value.NativeToolsAvailable, value.DesktopCreationAvailable, value.BrowserToolsAvailable, value.VisualToolsAvailable, value.TaskExecutionAvailable, value.DesktopOrganizationAvailable, value.WorkToolsAvailable);
    }
    public static (ActionPlan Plan, bool Complete) TaskPlan(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() is not (2 or 3) ||
            root.EnumerateObject().Select(value => value.Name).Distinct().Count() != root.EnumerateObject().Count() ||
            root.EnumerateObject().Any(value => value.Name is not ("reply" or "actions" or "task_complete")))
            throw new InvalidDataException("AI必须明确报告任务是否完成。");
        var completed = root.TryGetProperty("task_complete", out var complete);
        if (completed && complete.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new InvalidDataException("任务完成状态必须是布尔值。");
        return (Plan(JsonSerializer.Serialize(new { reply = root.GetProperty("reply"), actions = root.GetProperty("actions") })), completed && complete.GetBoolean());
    }
    public static ActionPlan Plan(string json)
    {
        var plan = JsonSerializer.Deserialize<ActionPlan>(json, JsonData.Options);
        if (plan is null || plan.Reply is null || plan.Actions is not { Length: <= 12 } ||
            plan.Actions.Any(action => action is null || !Actions.Kinds.Contains(action.Kind)))
            throw new InvalidDataException("AI没有返回有效的受约束桌面计划。");
        return plan;
    }
    public static async Task<byte[]> ReadBoundedAsync(HttpContent content, int maximum, CancellationToken cancellation)
    {
        if (content.Headers.ContentLength > maximum) throw new InvalidDataException("服务响应超出长度限制。");
        await using var input = await content.ReadAsStreamAsync(cancellation);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation)) != 0)
        {
            if (output.Length + count > maximum) throw new InvalidDataException("服务响应超出长度限制。");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }
}

// HttpClient belongs to the caller; neither this adapter nor the server owns desktop execution.
public sealed class GatewayClient(HttpClient http, Uri endpoint, string token)
{
    public async Task<TokenInfo?> InspectTokenReminderAsync(CancellationToken cancellation)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "v1/token-reminder"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // Optional surface on older gateways.
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("暂时无法读取Token提醒。");
        var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 8192, cancellation);
        var snapshot = JsonSerializer.Deserialize<TokenReminderSnapshot>(bytes, JsonData.Options);
        if (snapshot?.Quota is not { } quota || snapshot.ReminderThreshold is < 0 or > 1_000_000_000_000 ||
            quota.Revoked || quota.ExpiresAt <= DateTimeOffset.UtcNow || quota.TokenLimit < 0 || quota.UsedTokens < 0 || quota.ReservedTokens < 0 ||
            quota.Variants is not { Length: > 0 and <= 2 } || quota.Variants.Any(v => v is not ("light" or "pro")))
            throw new InvalidDataException("服务器没有返回有效的额度提醒。");
        cancellation.ThrowIfCancellationRequested(); return quota with { ReminderThreshold = snapshot.ReminderThreshold };
    }
    // Validates the caller's token without starting a paid model request.
    public async Task<TokenInfo> InspectTokenAsync(CancellationToken cancellation)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "v1/token"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(response.StatusCode == HttpStatusCode.Unauthorized
                ? "登录凭据或 API key已失效，请重新连接。"
                : "服务器暂时无法验证令牌，请稍后重试。");
        var bytes = await GatewayValidation.ReadBoundedAsync(response.Content, 8192, cancellation);
        var info = JsonSerializer.Deserialize<TokenInfo>(bytes, JsonData.Options);
        if (info is null || info.Revoked || info.ExpiresAt <= DateTimeOffset.UtcNow || info.TokenLimit < 0 ||
            info.UsedTokens < 0 || info.ReservedTokens < 0 || info.ReminderThreshold is < 0 or > 1_000_000_000_000 || info.Variants is not { Length: > 0 and <= 2 } ||
            info.Variants.Any(value => value is not ("light" or "pro")))
            throw new InvalidDataException("服务器没有返回有效的令牌信息。");
        cancellation.ThrowIfCancellationRequested();
        return info;
    }
    public async Task<GatewayReply> PlanAsync(GatewayRequest request, CancellationToken cancellation, Action<string>? progress = null)
    {
        GatewayValidation.Request(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "v1/plan"));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (progress is not null) message.Headers.Accept.Add(new(GatewayStreaming.MediaType));
        message.Content = JsonContent.Create(request, options: JsonData.Options);
        using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode)
        {
            // Do not reflect arbitrary server/proxy bodies into UI or persistent chat.
            throw new InvalidOperationException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "登录凭据或 API key已失效，请打开「登录」重新连接。",
                HttpStatusCode.Forbidden => "当前Aurora令牌没有使用这个档位的权限。",
                HttpStatusCode.PaymentRequired => "Aurora令牌额度不足，请在服务端调整或重新签发。",
                HttpStatusCode.TooManyRequests => "请求过于频繁或已有请求在执行，请稍后重试。",
                HttpStatusCode.BadRequest => "网关拒绝了无效请求。",
                HttpStatusCode.UnprocessableEntity => "所选模型未配置此思考强度，请切换档位或调整模型配置。",
                HttpStatusCode.GatewayTimeout => "AI服务超时，未返回可执行计划。",
                HttpStatusCode.RequestEntityTooLarge => "模型已达到上下文或可用输出上限；本地记录和记忆已保留，未执行不完整计划。",
                _ => "AI网关暂时不可用，未返回可执行计划。"
            });
        }
        await using var input = await response.Content.ReadAsStreamAsync(cancellation);
        var reply = response.Content.Headers.ContentType?.MediaType == GatewayStreaming.MediaType
            ? await GatewayStreaming.ReadAsync(input, progress, cancellation)
            : await JsonSerializer.DeserializeAsync<GatewayReply>(input, JsonData.Options, cancellation)
                ?? throw new InvalidDataException("网关返回空计划。");
        if (reply.UsedTokens < 0) throw new InvalidDataException("网关返回无效用量。");
        if (request.ReasoningEffort is { } requested && (reply.Reasoning is not { } receipt || receipt.Requested != requested ||
            receipt.Applied != requested && !(requested == "medium" && receipt.Applied == "high")))
            throw new InvalidDataException("网关尚未支持当前思考档位，请更新网关后重试。");
        GatewayValidation.Plan(JsonSerializer.Serialize(reply.Plan, JsonData.Options));
        if (reply.Correction is { } correction && (!request.RecoverableErrorsAvailable || !GatewayCorrections.Valid(correction) ||
            reply.Plan.Actions.Length != 0 || reply.Plan.Reply.Length != 0 || reply.ToolCalls is not null || reply.MemoryChanges is not null || reply.TaskComplete is not null || reply.ProviderContinuation is not null))
            throw new InvalidDataException("网关混合了未执行的纠正反馈与结果或未声明纠正能力。");
        if (reply.MemoryChanges is not null)
        {
            if (!request.UserMemoryAvailable || reply.ToolCalls is { Length: > 0 }) throw new InvalidDataException("未声明记忆能力或工具轮不能发布记忆。");
            ClearDesk.GatewayProtocol.UserMemory.Validate(reply.MemoryChanges, request.Request, request.UserMemory ?? []);
        }
        if (reply.ToolCalls is { Length: > 0 })
        {
            LocalTools.ValidateCalls(reply.ToolCalls, request.LargeFileToolsAvailable);
            NativeToolCatalog.ValidateMode(reply.ToolCalls, request.NativeToolsAvailable, request.DesktopCreationAvailable, request.BrowserToolsAvailable, request.VisualToolsAvailable, request.TaskExecutionAvailable, request.DesktopOrganizationAvailable, request.WorkToolsAvailable);
            if (!request.LocalToolsAvailable || reply.Plan.Actions.Length != 0 || reply.Plan.Reply.Length != 0)
                throw new InvalidDataException("网关混合了工具调用与未执行的组件计划。");
        }
        if (!request.DesktopCreationAvailable && reply.Plan.Actions.Any(action => Actions.CreationKinds.Contains(action.Kind)))
            throw new InvalidDataException("网关返回了客户端不支持的自制桌面操作。");
        cancellation.ThrowIfCancellationRequested();
        return reply;
    }
}
