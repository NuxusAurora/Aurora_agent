using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WindowSizePreferences? _proWindowSize;
    private Action<double, double, double, double>? _resizeInputSurface;
    private bool _proSizeApplied;
    private DispatcherTimer? _variantSizeTimer;
    private Action<bool>? _setStandalone;
    private Action<bool>? _setVariantPresentationVisible;
    private VariantHandoffWindow? _variantHandoff;
    private CancellationTokenSource? _variantHandoffCancellation;
    private bool _variantPresentationSuspended;
    internal bool HasVariantHandoffFrame => _variantHandoff?.IsVisible == true;
    private HwndSource? _variantWindowSource;
    private int _variantSizeGeneration;
    internal bool IsVariantSizeTransitioning => _variantSizeTimer is not null;
    internal string VariantSizePhase { get; private set; } = "idle";
    internal bool HasProSizing => _proWindowSize is not null && SelectedVariant == AgentVariant.Pro;
    internal void BindProWindowSize(WindowSizePreferences preference)
    {
        _proWindowSize = preference;
        ApplyVariantWindowSize();
    }
    internal void BindSurfaceResize(Action<double, double, double, double> resize) => _resizeInputSurface = resize;
    internal void BindVariantHost(Action<bool> setStandalone, Action<bool>? setPresentationVisible = null)
    {
        _setStandalone = setStandalone;
        _setVariantPresentationVisible = setPresentationVisible;
        _variantWindowSource ??= HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _variantWindowSource?.AddHook(VariantWindowHook);
        Closed += (_, _) => { _variantWindowSource?.RemoveHook(VariantWindowHook); _variantWindowSource = null; };
        if (IsLoaded) _setStandalone(true);
    }
    private IntPtr VariantWindowHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int systemCommand = 0x0112, close = 0xF060;
        if (message != systemCommand || (wParam.ToInt64() & 0xFFF0) != close || SelectedVariant != AgentVariant.Pro) return IntPtr.Zero;
        handled = true;
        ExitProToLight(SystemParameters.ClientAreaAnimation);
        return IntPtr.Zero;
    }
    private void ApplyVariantWindowSize(bool animate = false)
    {
        if (_proWindowSize is null) return;
        var pro = SelectedVariant == AgentVariant.Pro;
        if (_proSizeApplied == pro && pro) return;
        StopChatBoundsMotion();
        var size = pro ? _proWindowSize.For(new(_screen.X, _screen.Y, _screen.Width, _screen.Height)) :
            new Size(360, Math.Max(44, Math.Min(440, _screen.Height - 48)));
        _proSizeApplied = pro;
        _historyExpanded = pro;
        _historyScrollToEnd = pro;
        ProResizeGrip.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        if (animate && IsLoaded) AnimateSurfaceSize(size, pro);
        else
        {
            StopVariantSizeMotion();
            _setStandalone?.Invoke(true);
            SetSurfaceSize(size);
            ApplyChatBounds(pro ? size.Height : CompactHeight, pro ? Math.Min(56, size.Height - 100) : 28);
            _revealInput?.Invoke(PresentedHeight);
        }
        QueueMessageRefresh();
    }
    private void AnimateSurfaceSize(Size target, bool pro)
    {
        StopVariantSizeMotion();
        var generation = _variantSizeGeneration;
        var startWidth = PresentedWidth;
        var startHeight = PresentedHeight;
        var targetVisibleHeight = pro ? target.Height : CompactHeight;
        var allocationHeight = pro ? target.Height : Math.Max(44, Math.Min(440, _screen.Height - 48));
        // Allocate once; animation changes only retained content and its native
        // viewport. Resizing a software-rendered HWND every frame invalidates
        // its backing surface before WPF has produced the replacement frame.
        SetSurfaceSize(new Size(Math.Ceiling(Math.Max(startWidth, target.Width)), Math.Ceiling(Math.Max(Height, allocationHeight))));
        PresentedWidth = startWidth;
        ChatSurface.HorizontalAlignment = HorizontalAlignment.Right;
        ChatSurface.Width = Math.Max(1, startWidth - 12);
        _revealInput?.Invoke(startHeight);
        var started = System.Diagnostics.Stopwatch.StartNew();
        const double first = 320, lightSecondStart = 400, total = 800;
        _variantSizeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            if (generation != _variantSizeGeneration) return;
            var elapsed = started.Elapsed.TotalMilliseconds;
            var firstProgress = Smooth(Math.Clamp(elapsed / first, 0, 1));
            var secondStart = pro ? first : lightSecondStart;
            var secondProgress = Smooth(Math.Clamp((elapsed - secondStart) / (total - secondStart), 0, 1));
            var width = pro ? Lerp(startWidth, target.Width, firstProgress) : Lerp(startWidth, target.Width, secondProgress);
            var visibleHeight = pro ? Lerp(startHeight, targetVisibleHeight, secondProgress) : Lerp(startHeight, targetVisibleHeight, firstProgress);
            VariantSizePhase = elapsed < first ? (pro ? "widening" : "flattening") :
                !pro && elapsed < lightSecondStart ? "one-row" : (pro ? "rising" : "shortening");
            PresentedWidth = width;
            ChatSurface.Width = Math.Max(1, width - 12);
            var heightChanged = PresentedHeight != visibleHeight;
            ApplyChatBounds(visibleHeight, Math.Clamp(visibleHeight - 100, 28, 56));
            if (!heightChanged) _revealInput?.Invoke(visibleHeight);
            if (elapsed < total) return;
            _variantSizeTimer?.Stop();
            _ = CompleteVariantHandoffAsync(target, allocationHeight, targetVisibleHeight, pro, generation);
        }, Dispatcher);
        _variantSizeTimer.Start();
    }
    private async Task CompleteVariantHandoffAsync(Size target, double allocationHeight, double visibleHeight, bool pro, int generation)
    {
        using var cancellation = new CancellationTokenSource();
        _variantHandoffCancellation = cancellation;
        try
        {
            VariantSizePhase = "handoff";
            UpdateLayout();
            var frame = VariantHandoffWindow.Capture(ChatSurface, new Size(target.Width, visibleHeight));
            var left = _screen.X + Math.Max(0, _screen.Width - target.Width - (target.Width >= _screen.Width - 24 ? 0 : 24));
            var top = _screen.Y + Math.Max(0, _screen.Height - visibleHeight - (visibleHeight >= _screen.Height - 24 ? 0 : 24));
            var bounds = new Rect(left, top, target.Width, visibleHeight);
            _variantHandoff = new VariantHandoffWindow(frame, bounds) { Topmost = Topmost };
            _variantHandoff.Show();
            await VariantHandoffWindow.WaitForPresentedFrameAsync(_variantHandoff, cancellation.Token);
            if (generation != _variantSizeGeneration) return;
            CommitVariantSurface(target, allocationHeight, visibleHeight, pro);
            await VariantHandoffWindow.WaitForPresentedFrameAsync(this, cancellation.Token);
            if (generation == _variantSizeGeneration) StopVariantSizeMotion();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (generation == _variantSizeGeneration)
            {
                // A failed presentation fence must not leave the selected mode
                // and native host disagreeing. Finish the same target without
                // the cover, restore visibility, and report the visual failure.
                try { if (!_messageClosed) CommitVariantSurface(target, allocationHeight, visibleHeight, pro); }
                catch (Exception fallback) { error = new AggregateException(error, fallback); }
                finally { StopVariantSizeMotion(); }
                ShowExternalError("窗口切换未能完成：" + error.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(_variantHandoffCancellation, cancellation))
            {
                _variantHandoffCancellation = null;
                CloseVariantHandoff();
            }
        }
    }

    private void CommitVariantSurface(Size target, double allocationHeight, double visibleHeight, bool pro)
    {
        _variantPresentationSuspended = true;
        _setVariantPresentationVisible?.Invoke(false);
        ChatSurface.Width = double.NaN;
        ChatSurface.HorizontalAlignment = HorizontalAlignment.Stretch;
        SetSurfaceSize(new Size(target.Width, allocationHeight));
        ApplyChatBounds(visibleHeight, pro ? Math.Min(56, target.Height - 100) : 28);
        _setStandalone?.Invoke(true);
        _revealInput?.Invoke(visibleHeight);
        UpdateLayout();
        _setVariantPresentationVisible?.Invoke(true);
        _variantPresentationSuspended = false;
    }

    private void CloseVariantHandoff()
    {
        if (_variantPresentationSuspended && !_messageClosed) _setVariantPresentationVisible?.Invoke(true);
        _variantPresentationSuspended = false;
        _variantHandoff?.Close();
        _variantHandoff = null;
    }
    private static double Lerp(double from, double to, double progress) => from + (to - from) * progress;
    private static double Smooth(double value) => value * value * (3 - 2 * value);
    private void StopVariantSizeMotion()
    {
        ++_variantSizeGeneration;
        _variantSizeTimer?.Stop();
        _variantSizeTimer = null;
        _variantHandoffCancellation?.Cancel();
        CloseVariantHandoff();
        ChatSurface.Width = double.NaN;
        ChatSurface.HorizontalAlignment = HorizontalAlignment.Stretch;
        VariantSizePhase = "idle";
    }
    private void SetSurfaceSize(Size size)
    {
        var left = _screen.X + Math.Max(0, _screen.Width - size.Width - (size.Width >= _screen.Width - 24 ? 0 : 24));
        var top = _screen.Y + Math.Max(0, _screen.Height - size.Height - (size.Height >= _screen.Height - 24 ? 0 : 24));
        Width = size.Width; Height = size.Height; PresentedWidth = Width;
        Left = left; Top = top;
        if (IsLoaded) _resizeInputSurface?.Invoke(Width, Height, left, top);
    }
    private void ProResize_OnDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!HasProSizing || !_historyExpanded) return;
        try { ResizeProWindow(Width - e.HorizontalChange, Height - e.VerticalChange); }
        catch (Exception error) { ShowExternalError("窗口尺寸未保存：" + error.Message); }
    }
    internal void ResizeProWindow(double width, double height)
    {
        if (!HasProSizing) return;
        var area = new Rect(_screen.X, _screen.Y, _screen.Width, _screen.Height);
        var size = new Size(Math.Clamp(width, Math.Min(360, area.Width), area.Width),
            Math.Clamp(height, Math.Min(240, area.Height), area.Height));
        _proWindowSize!.Save(size, area);
        StopChatBoundsMotion();
        ApplyChatBounds(Math.Min(PresentedHeight, size.Height), Math.Min(InputRow.Height.Value, size.Height - 100));
        SetSurfaceSize(size); RefreshMessageExpansion();
    }
}
