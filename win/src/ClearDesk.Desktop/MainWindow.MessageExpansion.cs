using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

// Presentation state only: requests, persisted layouts and native hosts keep their owners.
public partial class MainWindow
{
    private const double CompactHeight = 52;
    private string _fullFeedback = "";
    private bool _messageExpanded;
    private bool _messageOverflow;
    private bool _messageClosed;
    private int _messageMotionGeneration;
    private AnimationClock? _messageHintClock;
    private AnimationClock? _messageClickClock;
    private AnimationClock? _proClickClock;
    private DispatcherOperation? _messageRefresh;
    private Action<double>? _revealInput;
    internal bool MessageExpanded => _messageExpanded;
    internal bool MessageOverflow => _messageOverflow;
    internal string FullFeedback => _fullFeedback;
    internal bool MessageMotionClean => _messageHintClock is null && _messageClickClock is null && !MessageRotation.HasAnimatedProperties;

    private void InitializeMessageExpansion()
    {
        Request.TextChanged += (_, _) => QueueMessageRefresh();
        Request.SizeChanged += (_, _) => QueueMessageRefresh();
        Loaded += (_, _) => QueueMessageRefresh();
        FeedbackScroll.IsHitTestVisible = false;
        FeedbackScroll.PreviewMouseLeftButtonDown += (_, _) => Request.Focus();
    }

    internal void BindInputReveal(Action<double> reveal)
    {
        _revealInput = reveal;
        QueueMessageRefresh();
    }

    private void SetFeedback(string text)
    {
        DismissStartupWelcome();
        _fullFeedback = text;
        Feedback.Text = CompactText(text);
        _messageExpanded = false;
        FeedbackScroll.ScrollToTop();
        QueueMessageRefresh();
    }

    private void ClearFeedback() => SetFeedback("");
    private static string CompactText(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void QueueMessageRefresh()
    {
        if (_messageClosed || _messageRefresh is { Status: DispatcherOperationStatus.Pending }) return;
        _messageRefresh = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _messageRefresh = null;
            if (!_messageClosed) RefreshMessageExpansion();
        }));
    }

    private FormattedText MeasureMessage(string text, bool input)
    {
        var control = input ? (Control)Request : null;
        var measure = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection,
            new Typeface(control?.FontFamily ?? Feedback.FontFamily, control?.FontStyle ?? Feedback.FontStyle,
                control?.FontWeight ?? Feedback.FontWeight, control?.FontStretch ?? Feedback.FontStretch),
            control?.FontSize ?? Feedback.FontSize, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return measure;
    }

    private void RefreshMessageExpansion()
    {
        RefreshAgentVariant();
        var input = Request.Text.Length > 0;
        var text = input ? Request.Text : _fullFeedback;
        var available = Math.Max(1, Request.ActualWidth - 4);
        // Measure the complete string against the compact viewport, even while expanded.
        // A manual line break also carries information hidden by the one-line view.
        _messageOverflow = text.Length > 0 && (text.Contains('\n') || text.Contains('\r') || MeasureMessage(text, input).WidthIncludingTrailingWhitespace > available);
        _messageExpanded = _historyExpanded && _messageOverflow && input;
        MarkToggle.IsEnabled = true;
        AutomationProperties.SetName(MarkToggle, _historyExpanded ? "收起聊天记录" : "展开聊天记录");
        AutomationProperties.SetHelpText(MarkToggle, "点击查看或收起本次会话；长输入和提示也会显示全文。");
        var pro = HasProSizing && _historyExpanded;
        Request.TextWrapping = _messageExpanded || pro ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Request.VerticalContentAlignment = _messageExpanded || pro ? VerticalAlignment.Top : VerticalAlignment.Center;
        Request.CaretBrush = !input && _fullFeedback.Length > 0 && !_historyExpanded ? Brushes.Transparent : (Brush)FindResource("InputInk");
        Request.VerticalScrollBarVisibility = _messageExpanded || pro ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Feedback.Text = _messageExpanded ? _fullFeedback : CompactText(_fullFeedback);
        Feedback.TextWrapping = _messageExpanded ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Feedback.TextTrimming = _messageExpanded ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        Feedback.MaxHeight = _messageExpanded ? double.PositiveInfinity : 22;
        Feedback.VerticalAlignment = _messageExpanded ? VerticalAlignment.Top : VerticalAlignment.Center;
        FeedbackScroll.IsHitTestVisible = _messageExpanded && !input;
        var height = CompactHeight;
        if (_messageExpanded)
        {
            // Use the actual WPF control's wrapping and font fallback for height;
            // this avoids both clipping and excess space around mixed Chinese/Latin text.
            FrameworkElement content = input ? Request : Feedback;
            content.Measure(new Size(Math.Max(1, Request.ActualWidth), double.PositiveInfinity));
            height = Math.Clamp(Math.Ceiling(content.DesiredSize.Height) + 16, CompactHeight, Math.Max(CompactHeight, Math.Min(240, _screen.Height - 48)));
        }
        var inputHeight = Math.Max(36, height - 16);
        if (_historyExpanded)
        {
            var maximum = Math.Max(CompactHeight, Math.Min(440, _screen.Height - 48));
            // Give the transcript space while keeping the editable input at the bottom.
            height = Math.Min(maximum, height + 260);
            inputHeight = Math.Min(inputHeight, Math.Max(36, height - 140));
            if (HasProSizing) { height = ProClientHeight; inputHeight = ProInputHeight(height); }
            else { height = Math.Min(maximum, Math.Max(height, 380)); inputHeight = Math.Min(136, Math.Max(36, height - 140)); }
        }
        RefreshProLayout();
        RefreshChatHistory();
        RefreshReplyChoices();
        ReplyChoiceQuestion.Visibility = _historyExpanded ? Visibility.Collapsed : Visibility.Visible;
        if (ReplyChoicesPane.Visibility == Visibility.Visible)
        {
            Feedback.Text = "输入你的回答";
            Request.CaretBrush = (Brush)FindResource("InputInk");
        }
        if (!HasProSizing && ReplyChoicesPane.Visibility == Visibility.Visible)
        {
            ReplyChoicesPane.Measure(new Size(Math.Max(1, Composer.ActualWidth), 230));
            height = Math.Min(Math.Min(440, _screen.Height - 48), height + ReplyChoicesPane.DesiredSize.Height);
        }
        UpdateChatBounds(height, inputHeight);
        RefreshMessageHint();
        RefreshStartupWelcome();
        ProResizeGrip.Visibility = Visibility.Collapsed;
    }

    private void MarkToggle_OnClick(object sender, RoutedEventArgs e)
    {
        if (HasProSizing) { RotateProMark(); return; }
        CompleteStartupMotion(false);
        DismissStartupWelcome();
        StopTypingMotion();
        // Preserve the angle in the retained frame before native resize/render synchronization.
        var from = ThinkingRotation.Angle;
        RefreshMessageExpansion();
        _historyExpanded = !_historyExpanded;
        _historyScrollToEnd = _historyExpanded;
        RefreshMessageExpansion();
        FeedbackScroll.ScrollToTop();
        Request.Focus();
        if (IsBusy || IsVariantTransitioning || !SystemParameters.ClientAreaAnimation) return;
        // Opposite to the clockwise thinking motion, ending at the mark's symmetry.
        var generation = ++_messageMotionGeneration;
        var target = Math.Floor(from / MarkRestingInterval) * MarkRestingInterval - 360;
        var motion = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(720))
        { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        motion.Completed += (_, _) =>
        {
            if (_messageClosed || generation != _messageMotionGeneration) return;
            StopMessageClick();
        };
        Timeline.SetDesiredFrameRate(motion, 60);
        var previous = _messageClickClock;
        _messageClickClock = (AnimationClock)motion.CreateClock(true);
        ThinkingRotation.ApplyAnimationClock(RotateTransform.AngleProperty, _messageClickClock);
        _messageClickClock.Controller?.Begin();
        previous?.Controller?.Remove();
    }

    private void RotateProMark()
    {
        if (_messageClosed || IsVariantTransitioning || !SystemParameters.ClientAreaAnimation) return;
        var from = ProClickRotation.Angle;
        StopProClick();
        var motion = new DoubleAnimation(from, from + 360, TimeSpan.FromMilliseconds(720))
        { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        var clock = (AnimationClock)motion.CreateClock(true);
        clock.Completed += (_, _) => { if (ReferenceEquals(_proClickClock, clock)) StopProClick(); };
        _proClickClock = clock;
        ProClickRotation.ApplyAnimationClock(RotateTransform.AngleProperty, clock);
        clock.Controller?.Begin();
    }

    private void StopProClick()
    {
        _proClickClock?.Controller?.Remove(); _proClickClock = null;
        ProClickRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        ProClickRotation.Angle = 0;
    }

    private void RefreshMessageHint()
    {
        var hint = _messageOverflow && !_historyExpanded && !IsBusy && !IsVariantTransitioning && TypingMotionClean && !IsStartupAnimating && !_welcomeVisible;
        if (!hint || !SystemParameters.ClientAreaAnimation)
        {
            StopMessageHint();
            AgentMark.Opacity = !IsBusy && hint ? 0.7 : IsBusy ? AgentMark.Opacity : 1;
            return;
        }
        AgentMark.Opacity = 1;
        if (_messageHintClock is not null) return;
        var motion = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(3)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(motion, 60);
        _messageHintClock = (AnimationClock)motion.CreateClock(true);
        MessageRotation.ApplyAnimationClock(RotateTransform.AngleProperty, _messageHintClock);
        _messageHintClock.Controller?.Begin();
    }

    private void StopMessageHint()
    {
        _messageHintClock?.Controller?.Remove(); _messageHintClock = null;
        MessageRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        MessageRotation.Angle = 0;
    }

    private void StopMessageClick()
    {
        _messageClickClock?.Controller?.Remove(); _messageClickClock = null;
        ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        ThinkingRotation.Angle = 0;
    }

    private void StopMessageMotion()
    {
        ++_messageMotionGeneration;
        StopMessageHint();
        StopMessageClick();
        StopProClick();
    }

    private void CloseMessageExpansion()
    {
        _messageClosed = true;
        _messageRefresh?.Abort(); _messageRefresh = null;
        StopChatBoundsMotion();
        _revealInput = null;
        CloseChatHistory();
        StopMessageMotion();
    }
}
