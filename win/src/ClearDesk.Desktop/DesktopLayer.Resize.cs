using System.Windows;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    // Explicit Pro mode/resize command only. Chat folding still updates clips without resizing HWNDs.
    internal void ResizeSurface(Window window, double width, double height)
    {
        if (!_hosts.TryGetValue(window, out var host)) throw new InvalidOperationException("桌面窗口尚未挂载。");
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 24 || height <= 24) throw new ArgumentException("窗口尺寸无效。");
        _hosts[window] = host with { ViewportHeight = Math.Min(host.ViewportHeight ?? height, height), ViewportWidth = width };
        Place(window, window.Left, window.Top);
    }
}
