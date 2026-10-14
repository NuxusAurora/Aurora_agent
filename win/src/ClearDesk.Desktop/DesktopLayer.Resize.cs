using System.Windows;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    // Explicit Pro mode/resize command only. Chat folding still updates clips without resizing HWNDs.
    internal void ResizeSurface(Window window, double width, double height, double x, double y)
    {
        if (!_hosts.TryGetValue(window, out var host)) throw new InvalidOperationException("桌面窗口尚未挂载。");
        if (!double.IsFinite(width) || !double.IsFinite(height) || !double.IsFinite(x) || !double.IsFinite(y) || width <= 24 || height <= 24)
            throw new ArgumentException("窗口尺寸或坐标无效。");
        _hosts[window] = host with { ViewportHeight = Math.Min(host.ViewportHeight ?? height, height), ViewportWidth = width };
        // A WPF HWND's Left/Top changes coordinate meaning while SetParent moves
        // it between Explorer and the top level. Keep the caller's screen anchor.
        Place(window, x, y);
    }
}
