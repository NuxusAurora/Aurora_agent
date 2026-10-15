using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
    internal double PresentedHeight { get; private set; } = CompactHeight;

    internal BitmapSource CapturePanel()
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth), (int)Math.Ceiling(ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(this);
        var height = Math.Min(bitmap.PixelHeight, (int)Math.Ceiling(PresentedHeight));
        var crop = new CroppedBitmap(bitmap, new Int32Rect(0, bitmap.PixelHeight - height, bitmap.PixelWidth, height));
        // Match the native rounded viewport, including the launch sphere's moving
        // left edge. Pixels outside the visible background stay transparent.
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.PushClip(new RectangleGeometry(new Rect(bitmap.PixelWidth - PresentedWidth + 6, 6,
                PresentedWidth - 12, height - 12), 16, 16));
            drawing.DrawImage(crop, new Rect(0, 0, bitmap.PixelWidth, height));
            drawing.Pop();
        }
        var visible = new RenderTargetBitmap(bitmap.PixelWidth, height, 96, 96, PixelFormats.Pbgra32);
        visible.Render(visual);
        return visible;
    }

    private void UpdateChatBounds(double height, double inputHeight)
    {
        if (HasProSizing)
        {
            StopChatBoundsMotion();
            ApplyChatBounds(ProClientHeight, ProInputHeight(ProClientHeight));
            RefreshChatPresentation();
            return;
        }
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
            _chatFromHeight = PresentedHeight;
            _chatFromInputHeight = InputRow.Height.Value;
            _chatTransitionStarted = Stopwatch.GetTimestamp();
            _chatBoundsAnimating = true;
            // Animate only retained WPF content and its native clip, never HWND size.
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
            ApplyChatBounds(progress >= 1 ? _chatTargetHeight : _chatFromHeight + (_chatTargetHeight - _chatFromHeight) * eased,
                progress >= 1 ? _chatTargetInputHeight : _chatFromInputHeight + (_chatTargetInputHeight - _chatFromInputHeight) * eased);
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
        ChatSurface.Height = WindowStyle == WindowStyle.None ? height - 12 : height;
        if (PresentedHeight == height) return;
        PresentedHeight = height;
        UpdateLayout();
        _revealInput?.Invoke(height);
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
