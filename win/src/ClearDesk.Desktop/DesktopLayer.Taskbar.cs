using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    private readonly Func<IconRect[]> _readTaskbars;
    private DispatcherTimer? _taskbarTimer;
    private double _taskbarLift;
    internal bool TaskbarWatchClean => _taskbarTimer is null;
    internal string? TaskbarWarning { get; private set; }

    public DesktopLayer() : this(WindowsTaskbar.VisibleBottomEdges) { }
    internal DesktopLayer(Func<IconRect[]> readTaskbars) => _readTaskbars = readTaskbars;

    private void UpdateTaskbarWatch(Dispatcher dispatcher)
    {
        if (!_hosts.Values.Any(host => host.AvoidTaskbar))
        {
            if (_taskbarTimer is { } timer) { timer.Stop(); timer.Tick -= Taskbar_OnTick; _taskbarTimer = null; }
            _taskbarLift = 0;
            return;
        }
        if (_taskbarTimer is null)
        {
            // Auto-hide does not change WorkArea. Read only the Shell's visible
            // edge; idle ticks never reposition a window or touch its region.
            _taskbarTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(80) };
            _taskbarTimer.Tick += Taskbar_OnTick;
            _taskbarTimer.Start();
        }
        RefreshTaskbarAvoidance();
    }

    private void Taskbar_OnTick(object? sender, EventArgs args) => RefreshTaskbarAvoidance();

    internal void RefreshTaskbarAvoidance()
    {
        try
        {
            var bars = _readTaskbars();
            var lift = 0.0;
            foreach (var (window, host) in _hosts.Where(pair => pair.Value.AvoidTaskbar))
            {
                var scale = GetDpiForWindow(host.Handle) / 96.0;
                var left = host.X * scale;
                var right = (host.X + window.Width) * scale;
                var bottom = (host.Y + window.Height) * scale;
                foreach (var bar in bars)
                    if (right > bar.X && left < bar.X + bar.Width && bottom > bar.Y && host.Y * scale < bar.Y + bar.Height)
                        lift = Math.Max(lift, (bottom - bar.Y) / scale + 12);
            }
            _taskbarLift = lift;
            foreach (var (window, host) in _hosts.Where(pair => pair.Value.AvoidTaskbar).ToArray())
            {
                if (Math.Abs(host.Lift - lift) < 0.01) continue;
                var scale = GetDpiForWindow(host.Handle) / 96.0;
                var point = new Point { X = (int)Math.Round(host.X * scale), Y = (int)Math.Round((host.Y - lift) * scale) };
                if (!ScreenToClient(_parent, ref point) || !SetWindowPos(host.Handle, IntPtr.Zero, point.X, point.Y, 0, 0, 0x01 | 0x04 | 0x10))
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏避让定位失败。");
                // Move only the native container. Child size, clip, focus and
                // chat animation stay intact; a later tick retries failures.
                _hosts[window] = host with { Lift = lift };
            }
            TaskbarWarning = null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            // Keep the last known placement on a failed read, rather than
            // treating unavailable Shell geometry as a hidden taskbar.
            TaskbarWarning = error.Message;
        }
    }
}
