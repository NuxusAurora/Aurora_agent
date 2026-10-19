using System.IO;

namespace ClearDesk.Desktop;

public sealed record ChatMessage(string Speaker, string Text,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool IsUser = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] long? DurationMilliseconds = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool IsUserMessage => IsUser || Speaker == "你";
    [System.Text.Json.Serialization.JsonIgnore] public bool HasDuration => !IsUserMessage && DurationMilliseconds is >= 0;
    [System.Text.Json.Serialization.JsonIgnore] public string DurationText
    {
        get
        {
            if (!HasDuration) return "";
            var seconds = DurationMilliseconds!.Value / 1000;
            return seconds >= 3600 ? $"耗时 {seconds / 3600}小时{seconds / 60 % 60:00}分{seconds % 60:00}秒" :
                seconds >= 60 ? $"耗时 {seconds / 60}分{seconds % 60:00}秒" : $"耗时 {seconds}秒";
        }
    }
}

// Full transcript storage is independent of semantic conversation and user memory.
public sealed class ChatHistoryStore
{
    private readonly ConversationFile<ChatMessage[]> _file;
    public string Warning => _file.Warning;
    public ChatHistoryStore(string dataRoot) => _file = new(Path.Combine(dataRoot, "chat-history.json"), "聊天记录", long.MaxValue,
        messages => messages.All(message => message is not null && !string.IsNullOrWhiteSpace(message.Speaker) && !string.IsNullOrWhiteSpace(message.Text)));
    public ChatMessage[] Load() => _file.Load([]);
    public bool Save(IEnumerable<ChatMessage> messages) => _file.TrySave(messages.ToArray());
}
