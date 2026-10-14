using System.Windows;
using System.Windows.Controls.Primitives;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private WindowSizePreferences? _proWindowSize;
    private Action<double, double>? _resizeInputSurface;
    private bool _proSizeApplied;
    internal bool HasProSizing => _proWindowSize is not null && SelectedVariant == AgentVariant.Pro;
    internal void BindProWindowSize(WindowSizePreferences preference)
    {
        _proWindowSize = preference;
        ApplyVariantWindowSize();
    }
    internal void BindSurfaceResize(Action<double, double> resize) => _resizeInputSurface = resize;
    private void ApplyVariantWindowSize()
    {
        if (_proWindowSize is null) return;
        var pro = SelectedVariant == AgentVariant.Pro;
        if (_proSizeApplied == pro && pro) return;
        StopChatBoundsMotion();
        ApplyChatBounds(CompactHeight, 28);
        var size = pro ? _proWindowSize.For(new(_screen.X, _screen.Y, _screen.Width, _screen.Height)) :
            new Size(360, Math.Max(44, Math.Min(440, _screen.Height - 48)));
        SetSurfaceSize(size);
        _proSizeApplied = pro;
        _historyExpanded = pro;
        _historyScrollToEnd = pro;
        ProResizeGrip.Visibility = pro ? Visibility.Visible : Visibility.Collapsed;
        QueueMessageRefresh();
    }
    private void SetSurfaceSize(Size size)
    {
        PresentedWidth = size.Width; Width = size.Width; Height = size.Height;
        Left = _screen.X + Math.Max(0, _screen.Width - Width - (Width >= _screen.Width - 24 ? 0 : 24));
        Top = _screen.Y + Math.Max(0, _screen.Height - Height - (Height >= _screen.Height - 24 ? 0 : 24));
        if (IsLoaded) _resizeInputSurface?.Invoke(Width, Height);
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
