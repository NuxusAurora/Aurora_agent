using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    private readonly Func<IconRect[]> _readTaskbars;
    private readonly Func<Action, IDisposable>? _watchTaskbars;
    private DispatcherTimer? _taskbarTimer;
    private IDisposable? _taskbarWatch;
    private string? _taskbarWatchError;
    private bool _refreshingTaskbar;
    private double _taskbarLift;
    private static bool AvoidsTaskbar(Window window, Host host) => host.AvoidTaskbar &&
        (!host.Standalone || window.WindowStyle == WindowStyle.None);
    internal bool TaskbarWatchClean => _taskbarTimer is null && _taskbarWatch is null;
    internal string? TaskbarWarning { get; private set; }

    public DesktopLayer() : this(WindowsTaskbar.VisibleBottomEdges, WindowsTaskbar.WatchLocations) { }
    internal DesktopLayer(Func<IconRect[]> readTaskbars, Func<Action, IDisposable>? watchTaskbars = null)
    {
        _readTaskbars = readTaskbars;
        _watchTaskbars = watchTaskbars;
    }

    private void UpdateTaskbarWatch(Dispatcher dispatcher)
    {
        if (!_hosts.Values.Any(host => host.AvoidTaskbar))
        {
            if (_taskbarTimer is { } timer) { timer.Stop(); timer.Tick -= Taskbar_OnTick; _taskbarTimer = null; }
            try { _taskbarWatch?.Dispose(); _taskbarWatch = null; }
            catch (Win32Exception error) { TaskbarWarning = error.Message; }
            _taskbarLift = 0;
            return;
        }
        if (_taskbarTimer is null)
        {
            // Location events apply the current Shell edge immediately. The
            // frame-rate fallback also covers Shell builds with sparse events.
            try { _taskbarWatch ??= _watchTaskbars?.Invoke(RefreshTaskbarAvoidance); }
            catch (Win32Exception error) { _taskbarWatchError = error.Message; }
            _taskbarTimer = new DispatcherTimer(DispatcherPriority.Render, dispatcher) { Interval = TimeSpan.FromSeconds(1.0 / 60) };
            _taskbarTimer.Tick += Taskbar_OnTick;
            _taskbarTimer.Start();
        }
        RefreshTaskbarAvoidance();
    }

    private void Taskbar_OnTick(object? sender, EventArgs args) => RefreshTaskbarAvoidance();

    internal void RefreshTaskbarAvoidance()
    {
        if (_refreshingTaskbar) return;
        _refreshingTaskbar = true;
        try
        {
            var bars = _readTaskbars();
            var lift = 0.0;
            foreach (var (window, host) in _hosts.Where(pair => AvoidsTaskbar(pair.Key, pair.Value)))
            {
                var scale = GetDpiForWindow(host.Handle) / 96.0;
                var left = host.X * scale;
                var right = (host.X + window.Width) * scale;
                var bottom = (host.Y + window.Height) * scale;
                foreach (var bar in bars)
                    if (right > bar.X && left < bar.X + bar.Width && host.Y * scale < bar.Y + bar.Height)
                        lift = Math.Max(lift, (bottom + 12 * scale - bar.Y) / scale);
            }
            // The Shell supplies the animation curve. Never ease behind it:
            // reserve the gap before overlap, then track its current position.
            ApplyTaskbarLift(lift);
            TaskbarWarning = _taskbarWatchError;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            // Keep the last known placement on a failed read, rather than
            // treating unavailable Shell geometry as a hidden taskbar.
            TaskbarWarning = error.Message;
        }
        finally { _refreshingTaskbar = false; }
    }

    private void ApplyTaskbarLift(double lift)
    {
        var moves = _hosts.Where(pair => pair.Value.AvoidTaskbar &&
                Math.Abs(pair.Value.Lift - (AvoidsTaskbar(pair.Key, pair.Value) ? lift : 0)) >= 0.01)
            .Select(pair =>
            {
                var host = pair.Value;
                var targetLift = AvoidsTaskbar(pair.Key, host) ? lift : 0;
                var scale = GetDpiForWindow(host.Handle) / 96.0;
                var point = new Point { X = (int)Math.Round(host.X * scale), Y = (int)Math.Round((host.Y - targetLift) * scale) };
                if (!host.Standalone && !ScreenToClient(_parent, ref point)) throw new Win32Exception(Marshal.GetLastPInvokeError());
                return (Window: pair.Key, Host: host, Position: point, Lift: targetLift);
            }).ToArray();
        foreach (var group in moves.GroupBy(move => GetParent(move.Host.Handle)))
        {
            // DeferWindowPos requires one parent per batch. Top-level Light
            // and Explorer's dock containers must use separate batches.
            var batch = BeginDeferWindowPos(group.Count());
            if (batch == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
            foreach (var move in group)
            {
                batch = DeferWindowPos(batch, move.Host.Handle, IntPtr.Zero, move.Position.X, move.Position.Y, 0, 0, 0x01 | 0x04 | 0x10);
                // A failed DeferWindowPos frees the batch; never end it again.
                if (batch == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏避让定位失败。");
            }
            if (!EndDeferWindowPos(batch)) throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏避让定位失败。");
            foreach (var move in group) _hosts[move.Window] = move.Host with { Lift = move.Lift };
        }
        _taskbarLift = lift;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr BeginDeferWindowPos(int count);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EndDeferWindowPos(IntPtr batch);
}
