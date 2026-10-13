using System.ComponentModel;
using System.Runtime.InteropServices;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Read-only Windows adapter. Never changes Shell visibility, auto-hide or Z order.
internal static class WindowsTaskbar
{
    private delegate void WinEventProc(IntPtr hook, uint kind, IntPtr window, int objectId, int childId, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public uint Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnhookWinEvent(IntPtr hook);

    internal static IDisposable WatchLocations(Action changed) => new LocationWatch(changed);

    private sealed class LocationWatch : IDisposable
    {
        private readonly WinEventProc _callback;
        private GCHandle _root;
        private IntPtr _hook;
        internal LocationWatch(Action changed)
        {
            // Out-of-context callbacks run on this WPF message-loop thread.
            // Skip our process so the synchronized moves cannot feed back.
            _callback = (_, _, window, objectId, childId, _, _) =>
            {
                if (_hook != IntPtr.Zero && objectId == 0 && childId == 0 &&
                    DesktopLayer.ClassName(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") changed();
            };
            _root = GCHandle.Alloc(_callback);
            _hook = SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, _callback, 0, 0, 0x02);
            if (_hook == IntPtr.Zero)
            { _root.Free(); throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏位置监听不可用。"); }
        }
        public void Dispose()
        {
            if (_hook == IntPtr.Zero) return;
            if (!UnhookWinEvent(_hook)) throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏位置监听未能释放。");
            _hook = IntPtr.Zero;
            _root.Free();
        }
    }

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

    internal static IntPtr[] Handles()
    {
        var result = new HashSet<IntPtr>();
        foreach (var className in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            var after = IntPtr.Zero;
            // EnumWindows can omit the still-visible taskbar while Start/Search
            // is open. Query its exact class directly, including at startup.
            // No cached HWND or menu/keyboard state is needed.
            while (FindWindowEx(IntPtr.Zero, after, className, null) is var window && window != IntPtr.Zero && result.Add(window))
                after = window;
        }
        return [.. result];
    }

    internal static IconRect[] VisibleBottomEdges()
    {
        var result = new List<IconRect>();
        foreach (var window in Handles())
        {
            var edge = ReadBottomEdge(window);
            if (edge is { } rect) result.Add(rect);
        }
        return [.. result];
    }

    internal static IconRect? ReadBottomEdge(IntPtr window)
    {
        if (!DesktopLayer.IsWindowVisible(window)) return null;
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetWindowRect(window, out var bounds) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref info))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "无法读取系统任务栏边界。");
        var monitor = info.Monitor;
        return ClipBottomEdge(new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top),
            new(monitor.Left, monitor.Top, monitor.Right - monitor.Left, monitor.Bottom - monitor.Top), GetDpiForWindow(window) / 96.0);
    }
}
