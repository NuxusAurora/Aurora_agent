using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ClearDesk.Desktop;

internal static class NativeProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
    public static IntPtr Container(WidgetWindow window) => DesktopLayer.GetParent(new WindowInteropHelper(window).Handle);
    public static void VerifyPlacement(WidgetWindow window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var scale = GetDpiForWindow(handle) / 96.0;
        if (!GetWindowRect(handle, out var rect) || rect.Left != (int)Math.Round(window.Model.X * scale) || rect.Top != (int)Math.Round(window.Model.Y * scale))
            throw new InvalidOperationException("组件移动后位置与桌面配置不符。");
    }
    public static object Verify(WidgetWindow window)
    {
        var desktop = DesktopLayer.Verify(window);
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !IsWindowVisible(handle) || !GetWindowRect(handle, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            throw new InvalidOperationException("组件没有形成有效的原生窗口。");
        return new { id = window.Model.Id, visible_style = true, desktop, native_handle = handle.ToInt64(), pixel_left = rect.Left, pixel_top = rect.Top, pixel_width = rect.Right - rect.Left, pixel_height = rect.Bottom - rect.Top };
    }
}
