using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public partial class ThinkingThrottle : UserControl
{
    private int _selected = 3;
    private bool _running, _dragging, _animating;
    private double _position, _target, _velocity;
    private long _lastFrame;
    internal event Action<int>? GearSelected;
    internal double Position => _position;
    internal bool IsAnimating => _animating;
    internal int SelectedGear => _selected;
    internal static double DegreesPerSecond(int gear) => gear switch { 0 => 0, 1 => 45, 2 => 90, 3 => 150, 4 => 240, _ => 0 };
    public ThinkingThrottle()
    {
        InitializeComponent(); RefreshLabels();
        Unloaded += (_, _) => { _dragging = false; Gate.ReleaseMouseCapture(); StopMotion(); };
        Loaded += (_, _) => MoveTo(_running ? _selected : 0);
        IsKeyboardFocusWithinChanged += (_, _) => Housing.BorderBrush = new SolidColorBrush(IsKeyboardFocusWithin ? Colors.Coral : Color.FromRgb(80, 81, 85));
    }
    internal void Synchronize(int selected, bool running)
    {
        _ = ThinkingPreferences.EffortFor(selected);
        if (_selected == selected && _running == running) return;
        _selected = selected; _running = running; RefreshLabels();
        if (!_dragging) MoveTo(running ? selected : 0);
    }
    internal void SelectGear(int gear)
    {
        _ = ThinkingPreferences.EffortFor(gear);
        // The owner persists before publishing. A failed save restores this control.
        GearSelected?.Invoke(gear);
        MoveTo(_running ? _selected : 0);
    }
    private void OnPointerDown(object sender, MouseButtonEventArgs e)
    {
        Focus(); _dragging = true; Gate.CaptureMouse();
        MoveTo(Math.Clamp((96 - e.GetPosition(Gate).Y) / 21, 0, 4)); e.Handled = true;
    }
    private void OnPointerMove(object sender, MouseEventArgs e)
    { if (_dragging) { MoveTo(Math.Clamp((96 - e.GetPosition(Gate).Y) / 21, 0, 4)); e.Handled = true; } }
    private void OnPointerUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        var gear = (int)Math.Round(_target, MidpointRounding.AwayFromZero);
        _dragging = false; Gate.ReleaseMouseCapture(); SelectGear(gear); e.Handled = true;
    }
    private void OnCaptureLost(object sender, MouseEventArgs e)
    { if (_dragging) { _dragging = false; MoveTo(_running ? _selected : 0); } }
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var gear = e.Key switch { Key.Up or Key.Right => Math.Min(4, _selected + 1), Key.Down or Key.Left => Math.Max(0, _selected - 1), Key.Home => 0, Key.End => 4, _ => -1 };
        if (gear < 0) return; SelectGear(gear); e.Handled = true;
    }
    private void RefreshLabels()
    {
        TextBlock[] labels = [Gear0, Gear1, Gear2, Gear3, Gear4];
        for (var i = 0; i < labels.Length; i++) labels[i].Foreground = new SolidColorBrush(i == (_running ? _selected : 0) ? Colors.Coral : Color.FromRgb(184, 186, 189));
        var name = _selected == 0 ? "P · off" : "前进" + new[] { "", "一", "二", "三", "四" }[_selected] + " · " + ThinkingPreferences.EffortFor(_selected);
        ToolTip = _running ? name + "；换挡在下一轮请求生效" : "已停泊 P；下次启动：" + name;
        AutomationProperties.SetHelpText(this, ToolTip.ToString());
    }
    private void MoveTo(double target)
    {
        _target = target;
        if (!SystemParameters.ClientAreaAnimation || !IsLoaded) { _position = target; _velocity = 0; Paint(); return; }
        if (_animating) return;
        _animating = true; _lastFrame = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += OnFrame;
    }
    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp(); var dt = Math.Clamp((now - _lastFrame) / (double)Stopwatch.Frequency, 0, .032); _lastFrame = now;
        // Substeps keep the heavy, almost critically damped lever stable at low frame rates.
        for (var left = dt; left > 0;)
        { var step = Math.Min(.008, left); _velocity += ((_target - _position) * 150 - _velocity * 25) * step; _position = Math.Clamp(_position + _velocity * step, 0, 4); left -= step; }
        if (Math.Abs(_position - _target) < .002 && Math.Abs(_velocity) < .015) { _position = _target; _velocity = 0; StopMotion(); }
        Paint();
    }
    private void Paint() => LeverTravel.Y = -21 * _position;
    private void StopMotion() { if (!_animating) return; CompositionTarget.Rendering -= OnFrame; _animating = false; }
}
