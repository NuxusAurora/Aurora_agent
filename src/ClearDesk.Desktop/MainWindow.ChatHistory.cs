using System.Collections.ObjectModel;
using System.Windows;

namespace ClearDesk.Desktop;

// Current-session transcript belongs to the view, never the planner or layout store.
public partial class MainWindow
{
    private readonly ObservableCollection<ChatMessage> _chatHistory = [];
    private bool _historyExpanded;
    private bool _historyScrollToEnd;
    internal sealed record ChatMessage(string Speaker, string Text);
    internal bool HistoryExpanded => _historyExpanded;
    internal IReadOnlyList<ChatMessage> ChatHistory => _chatHistory;

    private void InitializeChatHistory() => HistoryItems.ItemsSource = _chatHistory;

    private void RecordChat(string speaker, string text)
    {
        if (_messageClosed || string.IsNullOrWhiteSpace(text)) return;
        // Preserve a reader's position when they are browsing older messages.
        _historyScrollToEnd |= !_historyExpanded || HistoryScroll.ScrollableHeight - HistoryScroll.VerticalOffset < 24;
        _chatHistory.Add(new(speaker, text));
        QueueMessageRefresh();
    }

    private void RefreshChatHistory()
    {
        HistoryPane.Visibility = _historyExpanded ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmpty.Visibility = _chatHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!_historyExpanded || !_historyScrollToEnd) return;
        HistoryScroll.UpdateLayout();
        HistoryScroll.ScrollToEnd();
        _historyScrollToEnd = false;
    }

    private void CloseChatHistory()
    {
        _historyExpanded = false;
        _historyScrollToEnd = false;
        HistoryItems.ItemsSource = null;
        _chatHistory.Clear();
    }
}
