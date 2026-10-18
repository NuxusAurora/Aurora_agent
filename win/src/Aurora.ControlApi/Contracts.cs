using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aurora.ControlApi;

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static JsonElement Element(object? value) => JsonSerializer.SerializeToElement(value, Options);
    // JSON Schema / OpenAPI keywords retain their specified camelCase spelling.
    public static JsonElement Schema(object value) => JsonSerializer.SerializeToElement(value);
}
public sealed record ApiTarget(string Mode, string? ConversationId = null, string? ToolSessionId = null);
public sealed record ApiRequest(string Operation, ApiTarget? Target, JsonElement Arguments);
public sealed record ApiOperation(string Name, string Description, JsonElement InputSchema,
    string Interaction = "direct", bool Available = true, string? Reason = null)
{
    public JsonElement OutputSchema { get; init; } = ApiJson.Schema(new { description = "Operation-specific observed result. Inspect job state and actual result; a closed interaction does not imply login, installation or recovery succeeded." });
    public bool MayChangeState { get; init; } = true;
    public JsonElement TargetSchema => TargetContract;
    internal static readonly JsonElement TargetContract = ApiJson.Schema(new
    {
        type = new[] { "object", "null" }, additionalProperties = false, required = new[] { "mode" },
        properties = new
        {
            mode = new { type = "string", @enum = new[] { "light", "pro" } },
            conversation_id = new { type = "string", pattern = "^[0-9a-fA-F]{32}$" },
            tool_session_id = new { type = "string", pattern = "^[0-9a-fA-F]{32}$" }
        }
    });
}
public sealed record ApiOutcome(object? Result, bool Success, string FailureCode = "partial_completion");
public interface IControlApiBackend
{
    Task<IReadOnlyList<ApiOperation>> DescribeAsync(ApiTarget? target, CancellationToken cancellation);
    Task<object?> ExecuteAsync(ApiRequest request, ApiExecutionContext context, CancellationToken cancellation);
}
public sealed class ApiException(string code, string message, int status = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
public sealed record ApiEvent(long Cursor, string State, string Message, DateTimeOffset Time);
public sealed record ApiArtifact(string Id, string MediaType, byte[] Bytes);
public sealed class ApiExecutionContext(Action<string, string> report, Func<string, byte[], string> artifact)
{
    public void Report(string message) => report("running", message);
    public void AwaitingUser(string message = "等待 Aurora 窗口中的操作") => report("awaiting_user", message);
    public string PublishArtifact(string mediaType, byte[] bytes) => artifact(mediaType, bytes);
}
