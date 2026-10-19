using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Display and scrolling belong to the view; full transcript storage is injected.
public partial class MainWindow
{
    private readonly ObservableCollection<ChatMessage> _chatHistory = [];
    private bool _historyExpanded;
    private bool _historyScrollToEnd;
    private ChatHistoryStore? _chatStore;
    internal bool HistoryExpanded => _historyExpanded;
    internal IReadOnlyList<ChatMessage> ChatHistory => _chatHistory;

    private void InitializeChatHistory(ChatHistoryStore? store)
    {
        _chatStore = store;
        if (store is not null) foreach (var message in store.Load()) _chatHistory.Add(message);
        _historyScrollToEnd = _chatHistory.Count > 0;
        HistoryItems.ItemsSource = _chatHistory;
    }
    private void ShowConversationWarning()
    {
        var warnings = new[] { _chatStore?.Warning ?? "", _projectHub?.Active.StorageWarning ?? "", _planner.ConversationWarning }.Where(text => text.Length > 0);
        var text = string.Join(" ", warnings);
        if (text.Length > 0 && !_fullFeedback.Contains(text, StringComparison.Ordinal))
            ShowFeedback(_fullFeedback.Length > 0 ? _fullFeedback + " " + text : text);
    }

    private void RecordChat(string speaker, string text, long? durationMilliseconds = null, RequestTokenUsage? tokenUsage = null)
    {
        if (_messageClosed || string.IsNullOrWhiteSpace(text)) return;
        if (_projectHub is not null)
        {
            _projectHub.Active.Append(speaker == "你" ? UserDisplayName : speaker, text, speaker == "你", durationMilliseconds, tokenUsage); return;
        }
        if (speaker == "Aurora") EndActivity();
        // Preserve a reader's position when they are browsing older messages.
        _historyScrollToEnd |= !_historyExpanded || HistoryScroll.ScrollableHeight - HistoryScroll.VerticalOffset < 24;
        _chatHistory.Add(new(speaker == "你" && _personalization is not null ? UserDisplayName : speaker, text, speaker == "你", durationMilliseconds, tokenUsage));
        _chatStore?.Save(_chatHistory.Where(message => !ReferenceEquals(message, _activityMessage)));
        ShowConversationWarning();
        QueueMessageRefresh();
    }

    private void ClearCurrentTranscript()
    {
        EndActivity();
        _chatHistory.Clear();
        _chatStore?.Save([]);
        _historyScrollToEnd = false;
        QueueMessageRefresh();
    }

    private void RefreshChatHistory()
    {
        if (!_historyExpanded) MoreFunctionsMenu.IsOpen = false;
        HistoryPane.Visibility = _historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmpty.Visibility = _chatHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!_historyExpanded || !_historyScrollToEnd) return;
        HistoryScroll.UpdateLayout();
        HistoryScroll.ScrollToEnd();
        _historyScrollToEnd = false;
    }

    private void HistoryText_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // A message has no independent viewport; keep wheel scrolling on the transcript.
        HistoryScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            { RoutedEvent = Mouse.MouseWheelEvent });
        e.Handled = true;
    }

    private void CloseChatHistory()
    {
        _historyExpanded = false;
        _historyScrollToEnd = false;
        HistoryItems.ItemsSource = null;
        _chatHistory.Clear();
    }
}
