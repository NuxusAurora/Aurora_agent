using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WindowSizePreferences? _proWindowSize;
    private Action<double, double, double, double>? _resizeInputSurface;
    private Action<bool>? _setStandalone;
    private HwndSource? _variantWindowSource;
    private bool _proSizeApplied, _applyingProWindowSize;
    private Rect? _proNormalBounds;
    private bool _proWasMaximized;
    internal bool IsVariantSizeTransitioning => false;
    internal string VariantSizePhase => "idle";
    internal bool HasProSizing => _proWindowSize is not null && SelectedVariant == AgentVariant.Pro;
    private double ProClientHeight => WindowClientArea.ActualHeight > 0 ? WindowClientArea.ActualHeight : Height;

    internal void BindProWindowSize(WindowSizePreferences preference)
    {
        if (_proWindowSize is null)
        {
            WindowClientArea.SizeChanged += ProClientArea_OnSizeChanged;
            Closed += (_, _) => WindowClientArea.SizeChanged -= ProClientArea_OnSizeChanged;
        }
        _proWindowSize = preference;
        ApplyVariantWindowSize();
    }
    internal void BindSurfaceResize(Action<double, double, double, double> resize) => _resizeInputSurface = resize;
    internal void BindVariantHost(Action<bool> setStandalone)
    {
        _setStandalone = setStandalone;
        _variantWindowSource ??= HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _variantWindowSource?.AddHook(VariantWindowHook);
        Closed += (_, _) => { _variantWindowSource?.RemoveHook(VariantWindowHook); _variantWindowSource = null; };
        if (IsLoaded) _setStandalone(true);
    }
    private IntPtr VariantWindowHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int systemCommand = 0x0112, close = 0xF060, exitSizeMove = 0x0232;
        if (message == exitSizeMove && HasProSizing && WindowState == WindowState.Normal)
        {
            try
            {
                _proNormalBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
                var area = new Rect(_screen.X, _screen.Y, _screen.Width, _screen.Height);
                _proWindowSize!.Save(new Size(Math.Min(ActualWidth, area.Width), Math.Min(ActualHeight, area.Height)), area);
            }
            catch (Exception error) { ShowExternalError("窗口尺寸未保存：" + error.Message); }
        }
        if (message != systemCommand || (wParam.ToInt64() & 0xFFF0) != close || SelectedVariant != AgentVariant.Pro) return IntPtr.Zero;
        handled = true;
        ExitProToLight(false);
        return IntPtr.Zero;
    }
    private void ApplyVariantWindowSize(bool animate = false)
    {
        if (_proWindowSize is null) return;
        var pro = SelectedVariant == AgentVariant.Pro;
        if (_proSizeApplied == pro && pro) return;
        StopChatBoundsMotion();
        _applyingProWindowSize = true;
        try
        {
            if (!pro && _proSizeApplied)
            {
                _proWasMaximized = WindowState == WindowState.Maximized;
                _proNormalBounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            }
            _proSizeApplied = pro;
            _historyExpanded = _historyScrollToEnd = pro;
            WindowState = WindowState.Normal;
            MinWidth = pro ? Math.Min(360, _screen.Width) : 0;
            MinHeight = pro ? Math.Min(240, _screen.Height) : 0;
            WindowStyle = pro ? WindowStyle.SingleBorderWindow : WindowStyle.None;
            ResizeMode = pro ? ResizeMode.CanResize : ResizeMode.NoResize;
            Title = pro ? "Aurora-pro" : "Aurora-light";
            ChatSurface.Margin = new Thickness(pro ? 0 : 6);
            ChatSurface.CornerRadius = new CornerRadius(pro ? 0 : 16);
            ProResizeGrip.Visibility = Visibility.Collapsed;
            // Prepare mode-specific content before committing the smaller native
            // allocation. Otherwise the old Pro sidebar can occupy its first frame.
            RefreshProLayout();
            RefreshChatPresentation();
            var size = pro ? _proWindowSize.For(new(_screen.X, _screen.Y, _screen.Width, _screen.Height)) :
                new Size(360, Math.Max(44, Math.Min(440, _screen.Height - 48)));
            SetSurfaceSize(size, pro && _proNormalBounds is { } bounds ? bounds.Location : null);
            _setStandalone?.Invoke(true);
            if (pro && _proWasMaximized) WindowState = WindowState.Maximized;
            UpdateLayout();
            PresentedWidth = pro && WindowClientArea.ActualWidth > 0 ? WindowClientArea.ActualWidth : Width;
            var height = pro ? ProClientHeight : CompactHeight;
            ApplyChatBounds(height, pro ? ProInputHeight(height) : 28);
            _revealInput?.Invoke(height);
        }
        finally { _applyingProWindowSize = false; }
        QueueMessageRefresh();
    }
    private static double ProInputHeight(double height) => Math.Min(150, Math.Max(100, height - 130));
    private void ProClientArea_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_applyingProWindowSize || !HasProSizing || _messageClosed || e.NewSize.Height <= 0) return;
        StopChatBoundsMotion();
        PresentedWidth = e.NewSize.Width;
        ApplyChatBounds(e.NewSize.Height, ProInputHeight(e.NewSize.Height));
        RefreshProLayout();
        QueueMessageRefresh();
    }
    private void SetSurfaceSize(Size size, Point? position = null)
    {
        var left = position?.X ?? _screen.X + Math.Max(0, _screen.Width - size.Width - (size.Width >= _screen.Width - 24 ? 0 : 24));
        var top = position?.Y ?? _screen.Y + Math.Max(0, _screen.Height - size.Height - (size.Height >= _screen.Height - 24 ? 0 : 24));
        if (IsLoaded && _resizeInputSurface is { } resize)
        {
            // One native rectangle update; separate WPF property assignments each
            // produce a visible HWND resize/move before the next assignment.
            resize(size.Width, size.Height, left, top);
        }
        else
        {
            Width = size.Width; Height = size.Height;
            Left = left; Top = top;
        }
        PresentedWidth = size.Width;
    }
    private void ProResize_OnDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!HasProSizing) return;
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
        _applyingProWindowSize = true;
        try
        {
            WindowState = WindowState.Normal;
            SetSurfaceSize(size);
            UpdateLayout();
            PresentedWidth = WindowClientArea.ActualWidth;
            ApplyChatBounds(ProClientHeight, ProInputHeight(ProClientHeight));
        }
        finally { _applyingProWindowSize = false; }
        RefreshMessageExpansion();
    }
}
