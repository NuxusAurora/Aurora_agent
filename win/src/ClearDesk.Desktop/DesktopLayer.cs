using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explorer owns the desktop. Our native containers own only our WPF children.
// WPF cannot retain a system-layered style itself: HwndTarget removes that bit
// when UsesPerPixelOpacity is false. A native container supplies redirection on
// the modern NOREDIRECTIONBITMAP desktop without changing the Explorer window.
public sealed partial class DesktopLayer
{
    private const string HostClass = "ClearDesk.DesktopHost";
    private const long Child = 0x40000000, Popup = 0x80000000, Layered = 0x80000, NoRedirectionBitmap = 0x200000;
    private const long AppWindow = 0x40000, ToolWindow = 0x80;
    private readonly IntPtr _parent = FindDesktopContainer();
    private readonly Dictionary<Window, Host> _hosts = [];
    private sealed record Host(IntPtr Handle, double Inset, double Radius, double? ViewportHeight, double X, double Y, bool AvoidTaskbar,
        long WindowStyle, long ExtendedStyle, IntPtr PreviousParent, double Lift = 0, double? ViewportWidth = null, bool Standalone = false);
    private delegate bool EnumProc(IntPtr handle, IntPtr parameter);
    private delegate IntPtr WindowProc(IntPtr handle, uint message, IntPtr wparam, IntPtr lparam);
    private static readonly WindowProc Procedure = DefWindowProc;
    private static ushort _atom;
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct WindowClass
    {
        public uint Size, Style;
        public IntPtr Procedure;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? Menu;
        public string ClassName;
        public IntPtr SmallIcon;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? module);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint extended, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr handle, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder text, int length);
    [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr handle);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern IntPtr GetStyle(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetStyle(IntPtr handle, int index, IntPtr value);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr handle, ref Point point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(IntPtr handle, uint color, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr handle, out uint color, out byte alpha, out uint flags);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowRgn(IntPtr handle, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr handle, IntPtr region);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(IntPtr region, int x, int y);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern int GetRgnBox(IntPtr region, out Rect bounds);

    private static IntPtr FindDesktopContainer()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((handle, _) =>
        {
            if (ClassName(handle) is "Progman" or "WorkerW" && IsWindowVisible(handle) && FindWindowEx(handle, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            { found = handle; return false; }
            return true;
        }, IntPtr.Zero);
        return found != IntPtr.Zero ? found : throw new InvalidOperationException("没有找到 Windows 桌面容器。请确认资源管理器正在运行，再启动Aurora。");
    }
    internal static string ClassName(IntPtr handle)
    { var name = new StringBuilder(256); GetClassName(handle, name, name.Capacity); return name.ToString(); }

    public void Attach(Window window, double x, double y, double inset, double radius, uint? transparentColor = null, byte alpha = 255, bool mouseThrough = false, double? viewportHeight = null, bool avoidTaskbar = false)
    {
        if (viewportHeight is { } visibleHeight && (!double.IsFinite(visibleHeight) || visibleHeight <= inset * 2 || visibleHeight > window.Height))
            throw new ArgumentOutOfRangeException(nameof(viewportHeight));
        if (window.AllowsTransparency) throw new InvalidOperationException("桌面组件不能使用 WPF 逐像素透明绘制。");
        if (!IsWindow(_parent)) throw new InvalidOperationException("Windows 桌面容器已变化，请重新打开Aurora。");
        if (_hosts.ContainsKey(window)) throw new InvalidOperationException("组件已经挂载。");
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) throw new InvalidOperationException("组件窗口尚未创建。");
        var target = HwndSource.FromHwnd(handle)?.CompositionTarget ?? throw new InvalidOperationException("组件渲染目标尚未创建。");
        target.RenderMode = RenderMode.SoftwareOnly;
        var instance = GetModuleHandle(null);
        if (_atom == 0)
        {
            var windowClass = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(Procedure), Instance = instance, ClassName = HostClass };
            _atom = RegisterClassEx(ref windowClass);
            if (_atom == 0) throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件容器注册失败。");
        }
        var redirected = (GetStyle(_parent, -20).ToInt64() & NoRedirectionBitmap) != 0;
        var layered = redirected || transparentColor is not null || alpha < 255;
        var host = CreateWindowEx((uint)(0x80L | (layered ? Layered : 0L) | (mouseThrough ? 0x20L : 0L)), HostClass, window.Title, (uint)(Child | 0x02000000 | 0x04000000), 0, 0, 1, 1, _parent, IntPtr.Zero, instance, IntPtr.Zero);
        if (host == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件容器创建失败。");
        var previousStyle = GetStyle(handle, -16).ToInt64();
        var previousParent = GetParent(handle);
        try
        {
            if (layered && !SetLayeredWindowAttributes(host, transparentColor ?? 0, alpha, transparentColor is null ? 2u : 3u)) throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件合成方式设置失败。");
            SetStyle(handle, -16, new IntPtr((previousStyle & ~Popup) | Child));
            SetParent(handle, host);
            if (GetParent(handle) != host) throw new Win32Exception(Marshal.GetLastPInvokeError(), "组件无法进入桌面容器。");
            var extended = GetStyle(handle, -20).ToInt64();
            SetStyle(handle, -20, new IntPtr((extended & ~0x40000L & ~0x8L) | 0x80L));
            _hosts.Add(window, new(host, inset, radius, viewportHeight, x, y, avoidTaskbar, previousStyle, extended, previousParent));
            Place(window, x, y);
        }
        catch
        {
            _hosts.Remove(window);
            SetParent(handle, previousParent);
            SetStyle(handle, -16, new IntPtr(previousStyle));
            DestroyWindow(host);
            throw;
        }
        window.Closed += (_, _) => { _hosts.Remove(window); if (IsWindow(host)) DestroyWindow(host); UpdateTaskbarWatch(window.Dispatcher); };
        UpdateTaskbarWatch(window.Dispatcher);
    }
    internal void AttachStandalone(Window window, double x, double y, double viewportHeight, bool avoidTaskbar = false)
    {
        if (_hosts.ContainsKey(window)) throw new InvalidOperationException("窗口已经注册。");
        var handle = new WindowInteropHelper(window).Handle;
        var target = HwndSource.FromHwnd(handle)?.CompositionTarget ?? throw new InvalidOperationException("窗口尚未创建。");
        target.RenderMode = RenderMode.Default;
        var style = GetStyle(handle, -16).ToInt64();
        var extended = GetStyle(handle, -20).ToInt64();
        SetStyle(handle, -20, new IntPtr((extended & ~ToolWindow) | AppWindow));
        _hosts.Add(window, new(handle, 6, 16, viewportHeight, x, y, avoidTaskbar, style, extended, GetParent(handle), Standalone: true));
        window.Closed += (_, _) => { _hosts.Remove(window); UpdateTaskbarWatch(window.Dispatcher); };
        Place(window, x, y);
        UpdateTaskbarWatch(window.Dispatcher);
    }

    public void Place(Window window, double x, double y)
        => Place(window, x, y, redraw: true);

    internal bool IsStandalone(Window window) => _hosts.TryGetValue(window, out var host) && host.Standalone;

    internal void SetStandalone(Window window, bool standalone)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!_hosts.TryGetValue(window, out var host) || host.Standalone == standalone) return;
        if (host.Handle == handle) throw new InvalidOperationException("普通窗口不能改挂桌面宿主。");
        if (standalone)
        {
            if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target) target.RenderMode = RenderMode.Default;
            SetParent(handle, host.PreviousParent);
            SetStyle(handle, -16, new IntPtr((host.WindowStyle & ~Child) | Popup));
            SetStyle(handle, -20, new IntPtr((host.ExtendedStyle & ~ToolWindow) | AppWindow));
            ShowWindow(host.Handle, 0);
            _hosts[window] = host with { Standalone = true, Lift = 0 };
        }
        else
        {
            if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target) target.RenderMode = RenderMode.SoftwareOnly;
            SetStyle(handle, -16, new IntPtr((host.WindowStyle & ~Popup) | Child));
            SetParent(handle, host.Handle);
            SetStyle(handle, -20, new IntPtr((host.ExtendedStyle & ~AppWindow & ~0x8L) | ToolWindow));
            _hosts[window] = host with { Standalone = false };
        }
        // SetParent changes how WPF interprets Left/Top. The host record is the
        // last screen-space anchor committed before ownership changed.
        Place(window, host.X, host.Y);
        if (!standalone)
        {
            // Only release the child clip once the desktop host owns the final
            // viewport. Clearing it while still top-level exposes the backing
            // allocation for a frame during the ownership handoff.
            SetWindowRgn(handle, IntPtr.Zero, true);
            ShowWindow(host.Handle, 4);
        }
    }

    public void Reveal(Window window, double height, double? width = null)
    {
        if (!_hosts.TryGetValue(window, out var host))
            throw new InvalidOperationException("组件没有可见的桌面容器。");
        if (host.Standalone && window.WindowStyle != WindowStyle.None)
        {
            if (!double.IsFinite(height) || height <= 0 || width is { } w && (!double.IsFinite(w) || w <= 0))
                throw new ArgumentOutOfRangeException(nameof(height));
            _hosts[window] = host with { ViewportHeight = height, ViewportWidth = width };
            SetRegion(window, host, true);
            return;
        }
        // A tray-hidden ordinary window still owns a valid surface. Background
        // messages may finish layout/clip updates without making it visible.
        if (host.ViewportHeight is null || !host.Standalone && !IsWindowVisible(host.Handle))
            throw new InvalidOperationException("组件没有可见的桌面容器。");
        if (!double.IsFinite(height) || height <= host.Inset * 2 || height > window.Height + 0.01)
            throw new ArgumentOutOfRangeException(nameof(height));
        if (width is { } visibleWidth && (!double.IsFinite(visibleWidth) || visibleWidth <= host.Inset * 2 || visibleWidth > window.Width + 0.01))
            throw new ArgumentOutOfRangeException(nameof(width));
        var next = host with { ViewportHeight = Math.Min(height, window.Height), ViewportWidth = width is { } requested ? Math.Min(requested, window.Width) : null };
        SetRegion(window, next, redraw: true);
        _hosts[window] = next;
    }

    internal IconRect? VisibleBounds(Window window)
    {
        if (IsStandalone(window)) return null;
        return SurfaceViewportBounds(window);
    }

    internal IconRect? SurfaceViewportBounds(Window window)
    {
        var bounds = ShellDesktopIcons.Bounds(new WindowInteropHelper(window).Handle);
        if (bounds is not { } rect || !_hosts.TryGetValue(window, out var host) || host.ViewportHeight is not { } height) return bounds;
        if (host.Standalone && window.WindowStyle != WindowStyle.None) return rect;
        var visiblePixels = (int)Math.Round(height * GetDpiForWindow(host.Handle) / 96.0);
        var visibleWidth = host.ViewportWidth is { } width ? (int)Math.Round(width * GetDpiForWindow(host.Handle) / 96.0) : rect.Width;
        return new(rect.X + rect.Width - visibleWidth, rect.Y + rect.Height - visiblePixels, visibleWidth, visiblePixels);
    }

    // Dock layout uses the anchors, so re-rendering while lifted cannot bake in
    // a transient taskbar offset. Other consumers continue to see visible pixels.
    internal IconRect? LayoutBounds(Window window)
    {
        if (IsStandalone(window)) return null;
        var bounds = VisibleBounds(window);
        return bounds is { } rect && _hosts.TryGetValue(window, out var host)
            ? rect with { Y = rect.Y + (int)Math.Round(host.Lift * GetDpiForWindow(host.Handle) / 96.0) }
            : bounds;
    }

    private void Place(Window window, double x, double y, bool redraw)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!_hosts.TryGetValue(window, out var host) || (!host.Standalone && (GetParent(handle) != host.Handle || GetParent(host.Handle) != _parent)))
            throw new InvalidOperationException("组件没有嵌入桌面。");
        host = host with { X = x, Y = y, Lift = AvoidsTaskbar(window, host) ? _taskbarLift : 0 };
        var scale = GetDpiForWindow(host.Handle) / 96.0;
        var point = new Point { X = (int)Math.Round(x * scale), Y = (int)Math.Round((y - host.Lift) * scale) };
        var width = (int)Math.Round(window.Width * scale);
        var height = (int)Math.Round(window.Height * scale);
        if (host.Standalone)
        {
            if (!SetWindowPos(handle, IntPtr.Zero, point.X, point.Y, width, height, 0x04u | 0x10u | 0x40u))
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "独立窗口定位失败。");
            SetRegion(window, host, redraw);
            _hosts[window] = host;
            return;
        }
        // The WPF child stays at its container's origin. Only our container is
        // positioned in Explorer; HWND_TOP never raises it above ordinary apps.
        if (!ScreenToClient(_parent, ref point)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        var flags = 0x10u | (redraw ? 0x20u | 0x40u : 0x08u);
        if (!SetWindowPos(handle, IntPtr.Zero, 0, 0, width, height, flags) ||
            !SetWindowPos(host.Handle, IntPtr.Zero, point.X, point.Y, width, height, flags))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件定位失败。");
        SetRegion(window, host, redraw);
        _hosts[window] = host;
    }

    private static void SetRegion(Window window, Host host, bool redraw)
    {
        if (host.Standalone && window.WindowStyle != WindowStyle.None)
        {
            // Windows owns the caption and resize border. A Light viewport must
            // never clip them, including when the native window is maximized.
            var handle = new WindowInteropHelper(window).Handle;
            var existing = CreateRectRgn(0, 0, 0, 0);
            try { if (GetWindowRgn(handle, existing) != 0) SetWindowRgn(handle, IntPtr.Zero, redraw); }
            finally { if (existing != IntPtr.Zero) DeleteObject(existing); }
            return;
        }
        var scale = GetDpiForWindow(host.Handle) / 96.0;
        var width = (int)Math.Round(window.Width * scale);
        var height = (int)Math.Round(window.Height * scale);
        var top = host.ViewportHeight is { } visibleHeight ? height - (int)Math.Round(visibleHeight * scale) : 0;
        var inset = (int)Math.Round(host.Inset * scale);
        var diameter = (int)Math.Round(host.Radius * 2 * scale);
        var left = host.ViewportWidth is { } visibleWidth ? width - (int)Math.Round(visibleWidth * scale) : 0;
        var region = CreateRoundRectRgn(left + inset, top + inset, width - inset + 1, height - inset + 1, diameter, diameter);
        if (region == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError(), "桌面组件圆角区域创建失败。");
        var regionTarget = host.Standalone ? new WindowInteropHelper(window).Handle : host.Handle;
        if (SetWindowRgn(regionTarget, region, redraw) == 0)
        { var error = Marshal.GetLastPInvokeError(); DeleteObject(region); throw new Win32Exception(error, "桌面组件圆角区域设置失败。"); }
        // Windows owns the region after success and releases it on replacement.
    }
    public static object Verify(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var host = GetParent(handle);
        var parent = GetParent(host);
        var embedded = ClassName(host) == HostClass && ClassName(parent) is "Progman" or "WorkerW" &&
            (GetStyle(handle, -16).ToInt64() & Child) != 0 && (GetStyle(handle, -16).ToInt64() & Popup) == 0 &&
            (GetStyle(host, -16).ToInt64() & Child) != 0;
        var raisedDesktop = (GetStyle(parent, -20).ToInt64() & NoRedirectionBitmap) != 0;
        var layered = (GetStyle(host, -20).ToInt64() & Layered) != 0;
        var color = 0u; var flags = 0u; byte alpha = 0;
        var redirected = layered && GetLayeredWindowAttributes(host, out color, out alpha, out flags) && alpha == 255 && (flags & 2) != 0;
        var colorKey = redirected && (flags & 1) != 0;
        var compositionCompatible = raisedDesktop ? redirected : !layered || colorKey;
        var softwareRendering = HwndSource.FromHwnd(handle)?.CompositionTarget?.RenderMode == RenderMode.SoftwareOnly;
        var region = CreateRectRgn(0, 0, 0, 0);
        if (region == IntPtr.Zero) throw new InvalidOperationException("无法检查桌面组件区域。");
        bool roundedRegion;
        try
        {
            var kind = GetWindowRgn(host, region);
            GetRgnBox(region, out var bounds);
            roundedRegion = kind == 3 && !PtInRegion(region, bounds.Left, bounds.Top) &&
                PtInRegion(region, (bounds.Left + bounds.Right) / 2, (bounds.Top + bounds.Bottom) / 2);
        }
        finally { DeleteObject(region); }
        if (!embedded || !compositionCompatible || !softwareRendering || !roundedRegion || !IsWindowVisible(handle) || !IsWindowVisible(host) || IsIconic(handle))
            throw new InvalidOperationException("桌面挂载、合成方式或圆角区域验证失败。");
        return new { title = window.Title, embedded, native_container = host.ToInt64(), desktop_parent = parent.ToInt64(), parent_class = ClassName(parent), visible_style = true, minimized = false, raised_desktop = raisedDesktop, opaque_alpha_redirected = redirected && !colorKey, transparent_background = colorKey, transparency_color = color, software_rendering = softwareRendering, rounded_region = roundedRegion };
    }

    internal static bool VerifyStandalone(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var style = GetStyle(handle, -16).ToInt64();
        var parent = GetParent(handle);
        var extended = GetStyle(handle, -20).ToInt64();
        return ClassName(parent) != HostClass && (style & Child) == 0 &&
            (extended & AppWindow) != 0 && (extended & ToolWindow) == 0 && IsWindowVisible(handle);
    }
    internal static string StandaloneDiagnostic(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var parent = GetParent(handle);
        return $"parent={parent}, parentClass={ClassName(parent)}, style=0x{GetStyle(handle, -16).ToInt64():X}, visible={IsWindowVisible(handle)}";
    }
}
