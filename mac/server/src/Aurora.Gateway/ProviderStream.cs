using System.Text;
using System.Text.Json;

namespace Aurora.Gateway;

// Assemble provider deltas privately. Neither reasoning nor partial parameters are progress.
internal static class ProviderStream
{
    private sealed class Call
    {
        public string? Id;
        public readonly StringBuilder Name = new(), Arguments = new();
    }
    public static async Task<JsonDocument> ReadAsync(Stream input, Func<string, Task> progress, CancellationToken cancellation)
    {
        using var reader = new StreamReader(input, leaveOpen: true);
        var content = new StringBuilder();
        var reasoning = new StringBuilder();
        var calls = new SortedDictionary<int, Call>();
        JsonElement? usage = null;
        string? finish = null, lastActivity = null;
        var eventData = new StringBuilder();
        async Task<bool> ConsumeAsync()
        {
            if (eventData.Length == 0) return false;
            var data = eventData.ToString(); eventData.Clear();
            if (data == "[DONE]") return true;
            using var chunk = JsonDocument.Parse(data);
            var root = chunk.RootElement;
            if (root.TryGetProperty("error", out _)) throw new InvalidDataException("模型流返回错误。");
            if (root.TryGetProperty("usage", out var meter) && meter.ValueKind != JsonValueKind.Null) usage = meter.Clone();
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() > 1)
                throw new InvalidDataException("模型流的选项无效。");
            if (choices.GetArrayLength() == 0) return false; // OpenAI usage-only final chunk.
            var choice = choices[0];
            if (choice.GetProperty("index").GetInt32() != 0) throw new InvalidDataException("模型流的选项身份无效。");
            if (choice.TryGetProperty("finish_reason", out var ended) && ended.ValueKind != JsonValueKind.Null)
            {
                var value = ended.GetString();
                if (finish is not null && finish != value) throw new InvalidDataException("模型流的结束状态冲突。");
                finish = value;
            }
            string? activity = null;
            if (choice.TryGetProperty("delta", out var delta))
            {
                if (delta.TryGetProperty("reasoning_content", out var thought) && thought.ValueKind == JsonValueKind.String)
                { reasoning.Append(thought.GetString()); activity = "thinking"; }
                if (delta.TryGetProperty("content", out var text) && text.ValueKind == JsonValueKind.String)
                { content.Append(text.GetString()); activity = "planning"; }
                if (delta.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind != JsonValueKind.Null)
                {
                    foreach (var fragment in toolCalls.EnumerateArray())
                    {
                        var index = fragment.GetProperty("index").GetInt32();
                        if (index < 0) throw new InvalidDataException("工具流的身份无效。");
                        if (!calls.TryGetValue(index, out var call)) calls.Add(index, call = new());
                        if (fragment.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                        {
                            if (call.Id is not null && call.Id != id.GetString()) throw new InvalidDataException("工具流的身份冲突。");
                            call.Id = id.GetString();
                        }
                        if (fragment.TryGetProperty("type", out var type) && type.ValueKind != JsonValueKind.Null && type.GetString() != "function")
                            throw new InvalidDataException("工具流的类型无效。");
                        if (fragment.TryGetProperty("function", out var function))
                        {
                            if (function.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String) call.Name.Append(name.GetString());
                            if (function.TryGetProperty("arguments", out var arguments) && arguments.ValueKind == JsonValueKind.String) call.Arguments.Append(arguments.GetString());
                        }
                    }
                    activity = "planning";
                }
            }
            if (activity is not null && activity != lastActivity)
            { lastActivity = activity; await progress(activity); }
            return false;
        }
        var done = false;
        while (await reader.ReadLineAsync(cancellation) is { } line)
        {
            if (line.Length == 0)
            { if (await ConsumeAsync()) { done = true; break; } }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (eventData.Length != 0) eventData.Append('\n');
                eventData.Append(line[5..].TrimStart(' '));
            }
        }
        if (!done && eventData.Length != 0) done = await ConsumeAsync();
        cancellation.ThrowIfCancellationRequested();
        if (!done || finish is null) throw new InvalidDataException("模型流提前结束，未执行不完整计划。");
        if (calls.Keys.Where((value, index) => value != index).Any()) throw new InvalidDataException("工具流身份不连续。");
        return JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            choices = new[] { new { finish_reason = finish, message = new
            {
                content = content.ToString(), reasoning_content = reasoning.ToString(),
                tool_calls = calls.Values.Select(call => new { id = call.Id, type = "function", function = new { name = call.Name.ToString(), arguments = call.Arguments.ToString() } }).ToArray()
            } } },
            usage
        }));
    }
}
