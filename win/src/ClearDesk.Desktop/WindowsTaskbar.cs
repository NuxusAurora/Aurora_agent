using System.ComponentModel;
using System.Runtime.InteropServices;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Read-only Windows adapter. Never changes Shell visibility, auto-hide or Z order.
internal static class WindowsTaskbar
{
    private delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public uint Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);

    internal static IconRect? ClipBottomEdge(IconRect taskbar, IconRect monitor, double scale)
    {
        var left = Math.Max(taskbar.X, monitor.X);
        var top = Math.Max(taskbar.Y, monitor.Y);
        var right = Math.Min(taskbar.X + taskbar.Width, monitor.X + monitor.Width);
        var bottom = Math.Min(taskbar.Y + taskbar.Height, monitor.Y + monitor.Height);
        // An auto-hidden bar leaves a tiny activation strip on-screen. It is
        // not the visible taskbar, and moving for it causes pointless bouncing.
        if (right <= left || bottom - top <= 4 * scale || bottom != monitor.Y + monitor.Height || right - left <= bottom - top) return null;
        return new(left, top, right - left, bottom - top);
    }

    internal static IconRect[] VisibleBottomEdges()
    {
        var result = new List<IconRect>();
        Exception? failure = null;
        if (!EnumWindows((window, _) =>
        {
            if (DesktopLayer.ClassName(window) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd") || !DesktopLayer.IsWindowVisible(window)) return true;
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (!GetWindowRect(window, out var bounds) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref info))
            { failure = new Win32Exception(Marshal.GetLastPInvokeError(), "无法读取系统任务栏边界。"); return false; }
            var monitor = info.Monitor;
            var edge = ClipBottomEdge(new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top),
                new(monitor.Left, monitor.Top, monitor.Right - monitor.Left, monitor.Bottom - monitor.Top), GetDpiForWindow(window) / 96.0);
            if (edge is { } rect) result.Add(rect);
            return true;
        }, IntPtr.Zero) && failure is null) failure = new Win32Exception(Marshal.GetLastPInvokeError());
        if (failure is not null) throw failure;
        return [.. result];
    }
}
