using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private string? _modeApplicationRoot;
    private Func<AgentVariant, IPlanner>? _createModePlanner;
    internal bool ChangingAgentMode { get; private set; }
    internal event Action? SavingAgentMode;
    internal event Action<AgentVariant>? AgentModeChanged;

    internal void BindAgentModes(string applicationRoot, Func<AgentVariant, IPlanner> create)
    {
        _modeApplicationRoot = applicationRoot; _createModePlanner = create;
        Request.Text = ModeDraft(SelectedVariant).Load("");
        Closed += (_, _) =>
        {
            // Closing must still release the app even if a draft cannot be saved.
            ModeDraft(SelectedVariant).TrySave(Request.Text);
            _createModePlanner = null;
        };
    }

    private ConversationFile<string> ModeDraft(AgentVariant variant) =>
        new(Path.Combine(AgentModePaths.DataRoot(_modeApplicationRoot!, variant), "draft.json"), "模式草稿", long.MaxValue, value => value is not null);

    // Prepare all fallible reads/writes before publishing the persisted mode choice.
    private Action? PrepareAgentMode(AgentVariant target)
    {
        if (_createModePlanner is null || _modeApplicationRoot is null) return null;
        var planner = _createModePlanner(target);
        var history = new ChatHistoryStore(AgentModePaths.DataRoot(_modeApplicationRoot, target));
        var messages = history.Load();
        if (history.Warning.Length > 0) throw new IOException(history.Warning);
        var draftStore = ModeDraft(target); var draft = draftStore.Load("");
        if (draftStore.Warning.Length > 0) throw new IOException(draftStore.Warning);
        var previous = ModeDraft(SelectedVariant);
        SavingAgentMode?.Invoke();
        if (!previous.TrySave(Request.Text)) throw new IOException(previous.Warning);
        return () =>
        {
            EndActivity(); _chatHistory.Clear(); _chatStore = history;
            foreach (var message in messages) _chatHistory.Add(message);
            _historyScrollToEnd = true; _planner = planner;
            _queuedSteering.Clear(); _newWorkTask = false;
            _workWindow?.Close(); _workWindow = null;
            ClearFeedback(); Status.Text = ""; Result.Text = "";
            ChangingAgentMode = true;
            try { Request.Text = draft; AgentModeChanged?.Invoke(target); }
            finally { ChangingAgentMode = false; }
            ShowConversationWarning();
        };
    }
}
