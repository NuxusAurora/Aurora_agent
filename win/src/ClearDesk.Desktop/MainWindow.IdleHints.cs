using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

// Optional local advice. The view owns the popup, timer and input subscriptions.
public partial class MainWindow
{
    private IdleHintSchedule? _idleHints;
    private DispatcherTimer? _idleHintTimer;
    private Popup? _idleHintPopup;
    private IdleHintBubble? _idleHintBubble;
    private Point? _idleHintAnchor;
    internal bool IdleHintsClean => _idleHintTimer is null && _idleHints is null && _idleHintPopup is null && _idleHintBubble is null;
    internal bool IdleHintVisible => _idleHintPopup?.IsOpen == true;
    internal IdleHintBubble? IdleHintView => _idleHintBubble;

    private void InitializeIdleHints(TimeProvider? time = null)
    {
        _idleHints = new(time);
        _idleHintBubble = new() { Resources = Resources };
        _idleHintBubble.Dismissed += IdleHint_OnDismissed;
        _idleHintPopup = new()
        {
            Child = _idleHintBubble, PlacementTarget = ChatSurface, Placement = PlacementMode.Top,
            AllowsTransparency = true, StaysOpen = true, PopupAnimation = PopupAnimation.None,
            VerticalOffset = -8, HorizontalOffset = 8
        };
        _idleHintPopup.Opened += IdleHint_OnOpened;
        _idleHintPopup.Closed += IdleHint_OnPopupClosed;
        _idleHintTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _idleHintTimer.Tick += IdleHint_OnTick;
        Request.TextChanged += IdleHint_OnTextChanged;
        AddHandler(PreviewKeyDownEvent, new KeyEventHandler(IdleHint_OnKeyDown), true);
        AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(IdleHint_OnMouseDown), true);
        AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(IdleHint_OnMouseWheel), true);
        IsVisibleChanged += IdleHint_OnVisibility;
        Closed += IdleHint_OnClosed;
        if (IsVisible) _idleHintTimer.Start();
    }

    internal void ResetIdleHintsClock(TimeProvider time)
    {
        if (_idleHints is null) return;
        _idleHints = new(time);
        if (_idleHintPopup is not null) _idleHintPopup.IsOpen = false;
    }

    private void IdleHint_OnTick(object? sender, EventArgs e) => RefreshIdleHint();
    private void IdleHint_OnTextChanged(object sender, TextChangedEventArgs e) => RecordIdleHintActivity();
    private void IdleHint_OnKeyDown(object sender, KeyEventArgs e) => RecordIdleHintActivity();
    private void IdleHint_OnMouseDown(object sender, MouseButtonEventArgs e) => RecordIdleHintActivity();
    private void IdleHint_OnMouseWheel(object sender, MouseWheelEventArgs e) => RecordIdleHintActivity();
    private void IdleHint_OnDismissed(object? sender, EventArgs e) => RecordIdleHintActivity();
    private void IdleHint_OnClosed(object? sender, EventArgs e) => CloseIdleHints();
    private void IdleHint_OnOpened(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering += IdleHint_OnRendering;
        if (_idleHintBubble is { } bubble && !IdleHintLayer.Place(this, bubble)) RecordIdleHintActivity();
    }
    private void IdleHint_OnPopupClosed(object? sender, EventArgs e) => CompositionTarget.Rendering -= IdleHint_OnRendering;
    private void IdleHint_OnRendering(object? sender, EventArgs e)
    {
        if (!IdleHintVisible) return;
        RefreshIdleHint();
        if (IdleHintVisible && _idleHintBubble is { } bubble && !IdleHintLayer.Place(this, bubble)) RecordIdleHintActivity();
    }
    private void IdleHint_OnVisibility(object sender, DependencyPropertyChangedEventArgs e)
    {
        RecordIdleHintActivity();
        if (IsVisible) _idleHintTimer?.Start(); else _idleHintTimer?.Stop();
    }

    internal void RecordIdleHintActivity()
    {
        _idleHints?.Activity();
        if (_idleHintPopup is not null) _idleHintPopup.IsOpen = false;
    }

    internal void RefreshIdleHint()
    {
        if (_idleHints is null || _idleHintPopup is null || _idleHintBubble is null) return;
        // Existing notice popups keep priority without depending on their data or names.
        var noticeOpen = Content is Panel root && root.Children.OfType<Popup>().Any(popup => popup.IsOpen);
        var available = IsVisible && IsLoaded && !_messageClosed && !IsBusy && _connectionWindow is null
            && Request.Text.Length == 0 && !_historyExpanded && !IsStartupAnimating && !IsVariantTransitioning
            && TypingMotionClean && MarkToggle.ContextMenu?.IsOpen != true && !noticeOpen;
        var text = _idleHints.Poll(available);
        _idleHintPopup.IsOpen = text is not null;
        if (text is null) return;
        _idleHintBubble.Text = text;
        var anchor = ChatSurface.PointToScreen(new Point());
        if (anchor == _idleHintAnchor) return;
        _idleHintAnchor = anchor;
        _idleHintPopup.HorizontalOffset = 8.01;
        _idleHintPopup.HorizontalOffset = 8;
    }

    private void CloseIdleHints()
    {
        if (_idleHintTimer is { } timer) { timer.Stop(); timer.Tick -= IdleHint_OnTick; }
        _idleHintTimer = null;
        Request.TextChanged -= IdleHint_OnTextChanged;
        RemoveHandler(PreviewKeyDownEvent, new KeyEventHandler(IdleHint_OnKeyDown));
        RemoveHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(IdleHint_OnMouseDown));
        RemoveHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(IdleHint_OnMouseWheel));
        IsVisibleChanged -= IdleHint_OnVisibility;
        Closed -= IdleHint_OnClosed;
        if (_idleHintBubble is { } bubble) bubble.Dismissed -= IdleHint_OnDismissed;
        CompositionTarget.Rendering -= IdleHint_OnRendering;
        if (_idleHintPopup is { } popup)
        {
            popup.IsOpen = false; popup.Opened -= IdleHint_OnOpened; popup.Closed -= IdleHint_OnPopupClosed;
            popup.Child = null; popup.PlacementTarget = null;
        }
        _idleHintPopup = null; _idleHintBubble = null; _idleHints = null; _idleHintAnchor = null;
    }
}
