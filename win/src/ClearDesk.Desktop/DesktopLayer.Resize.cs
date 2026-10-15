using System.Windows;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    // Explicit Pro mode/resize command only. Chat folding still updates clips without resizing HWNDs.
    internal void ResizeSurface(Window window, double width, double height, double x, double y)
    {
        if (!_hosts.TryGetValue(window, out var host)) throw new InvalidOperationException("桌面窗口尚未挂载。");
        if (!double.IsFinite(width) || !double.IsFinite(height) || !double.IsFinite(x) || !double.IsFinite(y) || width <= 24 || height <= 24)
            throw new ArgumentException("窗口尺寸或坐标无效。");
        var next = host with { ViewportHeight = Math.Min(host.ViewportHeight ?? height, height), ViewportWidth = width, X = x, Y = y,
            Lift = AvoidsTaskbar(window, host) ? _taskbarLift : 0 };
        _hosts[window] = next;
        if (host.Standalone)
        {
            // WPF receives the resulting WM_SIZE/WM_MOVE and synchronizes its
            // properties. Do not expose width/height/x/y as four native states.
            var scale = GetDpiForWindow(host.Handle) / 96.0;
            if (!SetWindowPos(host.Handle, IntPtr.Zero, (int)Math.Round(x * scale), (int)Math.Round((y - next.Lift) * scale),
                (int)Math.Round(width * scale), (int)Math.Round(height * scale), 0x10u | 0x04u))
            {
                _hosts[window] = host;
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "独立窗口定位失败。");
            }
            SetRegion(window, next, true);
            return;
        }
        // A WPF HWND's Left/Top changes coordinate meaning while SetParent moves
        // it between Explorer and the top level. Keep the caller's screen anchor.
        Place(window, x, y);
    }
}
