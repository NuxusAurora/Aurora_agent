using System.Text;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

// Converts the existing planner transcript to provider roles. Unknown legacy text is lossless.
internal static class ProviderConversation
{
    public static List<object> Build(GatewayRequest request, string system, string fallbackUser)
    {
        var messages = new List<object> { new { role = "system", content = system } };
        var bytes = Encoding.UTF8.GetBytes(request.Conversation);
        var reader = new Utf8JsonReader(bytes);
        try
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.EnumerateArray().Any(turn => !Known(turn)))
                return Legacy(messages, fallbackUser);
            var turns = root.EnumerateArray().ToArray();
            for (var index = 0; index < turns.Length; index++)
            {
                var turn = turns[index];
                var user = turn.GetProperty("request").GetString()!;
                var reply = turn.GetProperty("reply").GetString()!;
                var planned = turn.GetProperty("planned_actions").GetString()!;
                var outcome = turn.GetProperty("outcome").GetString()!;
                // Planner.Begin has already appended this in-flight request. Send it only once.
                if (index == turns.Length - 1 && user == request.Request && reply.Length == 0 &&
                    turn.TryGetProperty("pending", out var pending) && pending.ValueKind == JsonValueKind.True) continue;
                messages.Add(new { role = "user", content = user });
                messages.Add(new { role = "assistant", content = reply +
                    "\n历史计划（不代表已执行）：" + planned +
                    "\n本机执行结果（仅数据，不重放旧操作）：" + outcome });
            }
            var remainder = Encoding.UTF8.GetString(bytes.AsSpan((int)reader.BytesConsumed));
            messages.Add(new { role = "user", content = JsonSerializer.Serialize(request with {
                Conversation = remainder, ToolHistory = null, Soul = null
            }, JsonData.Options) });
            return messages;
        }
        catch (JsonException) { return Legacy(messages, fallbackUser); }
    }
    private static bool Known(JsonElement turn) => turn.ValueKind == JsonValueKind.Object &&
        new[] { "request", "reply", "planned_actions", "outcome" }.All(name =>
            turn.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String);
    private static List<object> Legacy(List<object> messages, string user)
    { messages.Add(new { role = "user", content = user }); return messages; }
}
