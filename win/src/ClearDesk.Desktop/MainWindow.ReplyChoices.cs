using System.Windows;
using System.Windows.Controls;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private string? _replyChoicesSource;
    private string? _replyChoicesConversation;

    private void RefreshReplyChoices()
    {
        var last = _chatHistory.LastOrDefault();
        var source = !IsBusy && last is { IsUserMessage: false, Speaker: "Aurora" } ? last.Text : null;
        var conversation = _projectHub?.Active.Definition.Id ?? SelectedVariant.ToString();
        if (source == _replyChoicesSource && conversation == _replyChoicesConversation) return;
        _replyChoicesSource = source; _replyChoicesConversation = conversation;
        var choices = source is null ? null : ReplyChoices.Parse(source);
        ReplyChoiceItems.ItemsSource = choices?.Options;
        ReplyChoiceQuestion.Text = choices?.Question ?? "";
        ReplyChoicesPane.Visibility = choices is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void ReplyChoice_OnClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || sender is not Button { DataContext: string choice } button || !button.IsVisible || !button.IsDescendantOf(ReplyChoiceItems)) return;
        // A queued click from a different conversation must never submit there.
        var conversation = _projectHub?.Active.Definition.Id ?? SelectedVariant.ToString();
        if (conversation != _replyChoicesConversation || _chatHistory.LastOrDefault()?.Text != _replyChoicesSource) return;
        // Keep any text the user has already entered as part of their answer.
        var draft = Request.Text.Trim();
        await RunRequestAsync(draft.Length == 0 ? choice : choice + "\n" + draft);
        if (!_messageClosed) Request.Focus();
    }
}
