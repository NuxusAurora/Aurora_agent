using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace ClearDesk.Desktop;

// Only this adapter knows Explorer's native desktop hierarchy. No shell window is
// resized, hidden, destroyed or subclassed; we reparent our own HWNDs only.
public sealed class DesktopLayer
{
    private readonly IntPtr _parent = FindDesktopContainer();
    private readonly Dictionary<Window, (double X, double Y)> _positions = [];
    private const long Child = 0x40000000, Popup = 0x80000000;
    private delegate bool EnumProc(IntPtr handle, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder text, int length);
    [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr handle);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern IntPtr GetStyle(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetStyle(IntPtr handle, int index, IntPtr value);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr handle, ref Point point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);

    private static IntPtr FindDesktopContainer()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((handle, _) =>
        {
            var name = ClassName(handle);
            if (name is "Progman" or "WorkerW" && IsWindowVisible(handle) && FindWindowEx(handle, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            { found = handle; return false; }
            return true;
        }, IntPtr.Zero);
        return found != IntPtr.Zero ? found : throw new InvalidOperationException("没有找到 Windows 桌面容器。请确认资源管理器正在运行，再启动清桌。");
    }
    internal static string ClassName(IntPtr handle)
    { var name = new StringBuilder(256); GetClassName(handle, name, name.Capacity); return name.ToString(); }

    public void Attach(Window window, double x, double y)
    {
        if (!IsWindow(_parent)) throw new InvalidOperationException("Windows 桌面容器已变化，请重新打开清桌。");
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) throw new InvalidOperationException("组件窗口尚未创建。");
        var previous = GetStyle(handle, -16).ToInt64();
        SetStyle(handle, -16, new IntPtr((previous & ~Popup) | Child));
        Marshal.SetLastPInvokeError(0);
        SetParent(handle, _parent);
        if (GetParent(handle) != _parent)
        {
            var error = Marshal.GetLastPInvokeError();
            SetStyle(handle, -16, new IntPtr(previous));
            throw new Win32Exception(error, "无法把组件嵌入 Windows 桌面。");
        }
        var extended = GetStyle(handle, -20).ToInt64();
        SetStyle(handle, -20, new IntPtr((extended & ~0x40000L & ~0x8L) | 0x80L));
        _positions[window] = (x, y);
        window.Closed += (_, _) => _positions.Remove(window);
        Place(window, x, y);
    }
    public void Place(Window window, double x, double y)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!_positions.ContainsKey(window) || GetParent(handle) != _parent) throw new InvalidOperationException("组件没有嵌入桌面。");
        var scale = GetDpiForWindow(handle) / 96.0;
        var point = new Point { X = (int)Math.Round(x * scale), Y = (int)Math.Round(y * scale) };
        if (!ScreenToClient(_parent, ref point)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        // HWND_TOP orders our child within the desktop, never above normal apps.
        if (!SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, (int)Math.Round(window.Width * scale), (int)Math.Round(window.Height * scale), 0x10 | 0x20 | 0x40))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件定位失败。");
        _positions[window] = (x, y);
    }
    public static object Verify(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var parent = GetParent(handle);
        var embedded = parent != IntPtr.Zero && ClassName(parent) is "Progman" or "WorkerW" &&
            (GetStyle(handle, -16).ToInt64() & Child) != 0 && (GetStyle(handle, -16).ToInt64() & Popup) == 0;
        if (!embedded || !IsWindowVisible(handle) || IsIconic(handle)) throw new InvalidOperationException("桌面嵌入或可见性验证失败。");
        return new { title = window.Title, embedded, desktop_parent = parent.ToInt64(), parent_class = ClassName(parent), visible = true, minimized = false };
    }
}
