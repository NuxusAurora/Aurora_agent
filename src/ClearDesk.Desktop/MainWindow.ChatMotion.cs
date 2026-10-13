using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private const double ChatTransitionMilliseconds = 260;
    private double _chatTargetHeight = CompactHeight;
    private double _chatTargetInputHeight = 28;
    private double _chatFromHeight;
    private double _chatFromInputHeight;
    private long _chatTransitionStarted;
    private bool _chatBoundsAnimating;
    private DispatcherTimer? _chatTransitionTimer;
    internal bool ChatBoundsMotionClean => !_chatBoundsAnimating && _chatTransitionTimer is null;

    private void UpdateChatBounds(double height, double inputHeight)
    {
        var changed = Math.Abs(_chatTargetHeight - height) > 0.1 || Math.Abs(_chatTargetInputHeight - inputHeight) > 0.1;
        _chatTargetHeight = height;
        _chatTargetInputHeight = inputHeight;
        if (!SystemParameters.ClientAreaAnimation || !IsLoaded)
        {
            StopChatBoundsMotion();
            ApplyChatBounds(height, inputHeight);
        }
        else if (changed)
        {
            // A reversal starts from the currently presented geometry. Repeated layout
            // notifications with the same target must not restart the transition.
            StopChatBoundsMotion();
            _chatFromHeight = Height;
            _chatFromInputHeight = InputRow.Height.Value;
            _chatTransitionStarted = Stopwatch.GetTimestamp();
            _chatBoundsAnimating = true;
            // Native WM_SIZE synchronously enters WPF rendering. Schedule outside
            // CompositionTarget.Rendering to avoid re-entering the resize transaction.
            _chatTransitionTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
            { Interval = TimeSpan.FromSeconds(1.0 / 60) };
            _chatTransitionTimer.Tick += ChatBounds_OnTick;
            _chatTransitionTimer.Start();
        }
        RefreshChatPresentation();
    }

    private void ChatBounds_OnTick(object? sender, EventArgs e)
    {
        if (!_chatBoundsAnimating || sender != _chatTransitionTimer) return;
        if (_messageClosed) { StopChatBoundsMotion(); return; }
        var progress = SystemParameters.ClientAreaAnimation
            ? Math.Min(1, Stopwatch.GetElapsedTime(_chatTransitionStarted).TotalMilliseconds / ChatTransitionMilliseconds)
            : 1;
        var eased = 0.5 - Math.Cos(Math.PI * progress) / 2;
        try
        {
            ApplyChatBounds(_chatFromHeight + (_chatTargetHeight - _chatFromHeight) * eased,
                _chatFromInputHeight + (_chatTargetInputHeight - _chatFromInputHeight) * eased);
            if (progress >= 1)
            {
                StopChatBoundsMotion();
                RefreshChatPresentation();
                RefreshChatHistory();
            }
        }
        catch { StopChatBoundsMotion(); throw; }
    }

    private void ApplyChatBounds(double height, double inputHeight)
    {
        InputRow.Height = new GridLength(inputHeight);
        if (Math.Abs(Height - height) <= 0.01) return;
        var x = _screen.X + Math.Max(0, _screen.Width - Width - 24);
        var y = _screen.Y + Math.Max(0, _screen.Height - height - 24);
        // Keep using the platform's atomic resize/place transaction for every frame.
        if (_placeInput is { } place) place(x, y, height);
        else { Height = height; Left = x; Top = y; }
    }

    private void RefreshChatPresentation()
    {
        // Retain the transcript while it slides closed, then release its viewport.
        HistoryPane.Visibility = _historyExpanded || _chatBoundsAnimating ? Visibility.Visible : Visibility.Collapsed;
        HistoryPane.IsHitTestVisible = _historyExpanded;
    }

    private void StopChatBoundsMotion()
    {
        if (_chatTransitionTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= ChatBounds_OnTick;
            _chatTransitionTimer = null;
        }
        _chatBoundsAnimating = false;
    }
}
