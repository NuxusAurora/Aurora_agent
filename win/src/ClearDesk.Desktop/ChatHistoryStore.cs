using System.IO;

namespace ClearDesk.Desktop;

public sealed record ChatMessage(string Speaker, string Text,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool IsUser = false)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool IsUserMessage => IsUser || Speaker == "你";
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
