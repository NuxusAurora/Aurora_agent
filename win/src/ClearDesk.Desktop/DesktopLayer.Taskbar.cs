using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    private readonly Func<IconRect[]> _readTaskbars;
    private readonly Func<bool> _animateTaskbar;
    private DispatcherTimer? _taskbarTimer;
    private DispatcherTimer? _taskbarMotionTimer;
    private double _taskbarLift;
    private double _taskbarTargetLift;
    private double _taskbarFromLift;
    private long _taskbarMotionStarted;
    internal bool TaskbarWatchClean => _taskbarTimer is null && TaskbarMotionClean;
    internal bool TaskbarMotionClean => _taskbarMotionTimer is null;
    internal string? TaskbarWarning { get; private set; }

    public DesktopLayer() : this(WindowsTaskbar.VisibleBottomEdges) { }
    internal DesktopLayer(Func<IconRect[]> readTaskbars, Func<bool>? animateTaskbar = null)
    {
        _readTaskbars = readTaskbars;
        _animateTaskbar = animateTaskbar ?? (() => SystemParameters.ClientAreaAnimation);
    }

    private void UpdateTaskbarWatch(Dispatcher dispatcher)
    {
        if (!_hosts.Values.Any(host => host.AvoidTaskbar))
        {
            if (_taskbarTimer is { } timer) { timer.Stop(); timer.Tick -= Taskbar_OnTick; _taskbarTimer = null; }
            StopTaskbarMotion();
            _taskbarLift = _taskbarTargetLift = 0;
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
            SetTaskbarTarget(lift);
            TaskbarWarning = null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            // Keep the last known placement on a failed read, rather than
            // treating unavailable Shell geometry as a hidden taskbar.
            TaskbarWarning = error.Message;
        }
    }

    private void SetTaskbarTarget(double lift)
    {
        var changed = Math.Abs(_taskbarTargetLift - lift) >= 0.01;
        _taskbarTargetLift = lift;
        if (!_animateTaskbar())
        {
            StopTaskbarMotion();
            ApplyTaskbarLift(lift);
        }
        else if (changed || (_taskbarMotionTimer is null && Math.Abs(_taskbarLift - lift) >= 0.01))
        {
            // One presented offset for all containers. Reversals start here;
            // repeated Shell reads with the same target never restart motion.
            _taskbarFromLift = _taskbarLift;
            _taskbarMotionStarted = Stopwatch.GetTimestamp();
            if (_taskbarMotionTimer is null && _taskbarTimer is { } watch)
            {
                _taskbarMotionTimer = new DispatcherTimer(DispatcherPriority.Render, watch.Dispatcher)
                { Interval = TimeSpan.FromSeconds(1.0 / 60) };
                _taskbarMotionTimer.Tick += TaskbarMotion_OnTick;
                _taskbarMotionTimer.Start();
            }
        }
        else if (_taskbarMotionTimer is null) ApplyTaskbarLift(lift);
    }

    private void TaskbarMotion_OnTick(object? sender, EventArgs args)
    {
        if (sender != _taskbarMotionTimer) return;
        var progress = _animateTaskbar()
            ? Math.Min(1, Stopwatch.GetElapsedTime(_taskbarMotionStarted).TotalMilliseconds / 260)
            : 1;
        var eased = 0.5 - Math.Cos(Math.PI * progress) / 2;
        try
        {
            ApplyTaskbarLift(progress >= 1 ? _taskbarTargetLift : _taskbarFromLift + (_taskbarTargetLift - _taskbarFromLift) * eased);
            if (progress >= 1) StopTaskbarMotion();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            StopTaskbarMotion();
            TaskbarWarning = error.Message;
            // The watcher can retry from the last successfully applied frame.
        }
    }

    private void ApplyTaskbarLift(double lift)
    {
        var moves = _hosts.Where(pair => pair.Value.AvoidTaskbar && Math.Abs(pair.Value.Lift - lift) >= 0.01)
            .Select(pair =>
            {
                var host = pair.Value;
                var scale = GetDpiForWindow(host.Handle) / 96.0;
                var point = new Point { X = (int)Math.Round(host.X * scale), Y = (int)Math.Round((host.Y - lift) * scale) };
                if (!ScreenToClient(_parent, ref point)) throw new Win32Exception(Marshal.GetLastPInvokeError());
                return (Window: pair.Key, Host: host, Position: point);
            }).ToArray();
        if (moves.Length > 0)
        {
            // All native containers share the Explorer parent. Commit this
            // frame together, including the dock's visual and hit-test layers.
            var batch = BeginDeferWindowPos(moves.Length);
            if (batch == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
            foreach (var move in moves)
            {
                batch = DeferWindowPos(batch, move.Host.Handle, IntPtr.Zero, move.Position.X, move.Position.Y, 0, 0, 0x01 | 0x04 | 0x10);
                // A failed DeferWindowPos frees the batch; never end it again.
                if (batch == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏避让定位失败。");
            }
            if (!EndDeferWindowPos(batch)) throw new Win32Exception(Marshal.GetLastPInvokeError(), "任务栏避让定位失败。");
            foreach (var move in moves) _hosts[move.Window] = move.Host with { Lift = lift };
        }
        _taskbarLift = lift;
    }

    private void StopTaskbarMotion()
    {
        if (_taskbarMotionTimer is not { } timer) return;
        timer.Stop();
        timer.Tick -= TaskbarMotion_OnTick;
        _taskbarMotionTimer = null;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr BeginDeferWindowPos(int count);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EndDeferWindowPos(IntPtr batch);
}
