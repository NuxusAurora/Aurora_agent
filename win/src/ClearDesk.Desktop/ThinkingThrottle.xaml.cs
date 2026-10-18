using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public partial class ThinkingThrottle : UserControl
{
    private readonly MechanicalThrottle _mechanics = new();
    private int _selected = 3, _dragStartGear;
    private bool _running, _dragging, _moved, _animating;
    private double _dragStartY;
    private long _lastFrame;
    internal event Action<int>? GearSelected;
    internal double Position => _mechanics.Position;
    internal bool IsAnimating => _animating;
    internal int SelectedGear => _selected;
    internal static double DegreesPerSecond(int gear) => gear switch { 1 => 45, 2 => 90, 3 => 150, 4 => 240, _ => 0 };
    private bool Animate => SystemParameters.ClientAreaAnimation && IsLoaded;
    public ThinkingThrottle()
    {
        InitializeComponent(); RefreshLabels(); Paint();
        Unloaded += (_, _) => { _dragging = false; Gate.ReleaseMouseCapture(); _mechanics.FinishImmediately(); StopMotion(); Paint(); };
        Loaded += (_, _) => { _mechanics.Select(_selected, false); Paint(); };
        IsKeyboardFocusWithinChanged += (_, _) => Housing.BorderBrush = new SolidColorBrush(IsKeyboardFocusWithin ? Colors.Coral : Color.FromRgb(80, 81, 85));
    }
    internal void Synchronize(int selected, bool running)
    {
        _ = ThinkingPreferences.EffortFor(selected);
        _selected = selected; _running = running; RefreshLabels();
        _mechanics.Select(selected, Animate); RefreshMotion();
    }
    internal void SelectGear(int gear)
    {
        _ = ThinkingPreferences.EffortFor(gear);
        _mechanics.Select(gear, Animate); PublishSelection(); RefreshMotion();
    }
    private void PublishSelection()
    {
        GearSelected?.Invoke(_mechanics.Gear);
        // The owner persists before acknowledging. A failed save restores the old gear.
        _mechanics.Select(_selected, Animate); RefreshLabels();
    }
    private void OnPointerDown(object sender, MouseButtonEventArgs e)
    {
        Focus(); BeginLeverDrag(e.GetPosition(Gate).Y); Gate.CaptureMouse(); e.Handled = true;
    }
    internal void BeginLeverDrag(double y)
    { _dragging = true; _moved = false; _dragStartY = y; _dragStartGear = _selected; _mechanics.BeginDrag(); }
    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        DragLeverTo(e.GetPosition(Gate).Y); e.Handled = true;
    }
    internal void DragLeverTo(double y)
    {
        if (!_dragging) return;
        var delta = _dragStartY - y;
        _moved |= Math.Abs(delta) >= 3;
        if (_moved && _mechanics.DragTo(_dragStartGear + delta / 28, Animate)) PublishSelection();
        RefreshMotion();
    }
    private void OnPointerUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        EndLeverDrag(e.GetPosition(Gate).Y); Gate.ReleaseMouseCapture(); e.Handled = true;
    }
    internal void EndLeverDrag(double y)
    {
        if (!_dragging) return;
        _dragging = false; _mechanics.EndDrag(Animate);
        if (!_moved) SelectGear((int)Math.Round(Math.Clamp(1 + (96 - y) / 28, 1, 4), MidpointRounding.AwayFromZero));
        RefreshMotion();
    }
    private void OnCaptureLost(object sender, MouseEventArgs e)
    { if (_dragging) { _dragging = false; _mechanics.EndDrag(Animate); RefreshMotion(); } }
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var gear = e.Key switch { Key.Up or Key.Right => Math.Min(4, _selected + 1), Key.Down or Key.Left => Math.Max(1, _selected - 1), Key.Home => 1, Key.End => 4, _ => -1 };
        if (gear < 0) return; SelectGear(gear); e.Handled = true;
    }
    private void RefreshLabels()
    {
        TextBlock[] labels = [Gear1, Gear2, Gear3, Gear4];
        for (var i = 0; i < labels.Length; i++) labels[i].Foreground = new SolidColorBrush(i + 1 == _selected ? Colors.Coral : Color.FromRgb(184, 186, 189));
        var name = "前进" + new[] { "", "一", "二", "三", "四" }[_selected] + " · " + ThinkingPreferences.EffortFor(_selected);
        ToolTip = _running ? name + "；换挡在下一轮请求生效" : name;
        AutomationProperties.SetHelpText(this, ToolTip.ToString());
    }
    private void RefreshMotion()
    {
        Paint();
        if (!_mechanics.IsMoving) { StopMotion(); return; }
        if (_animating) return;
        _animating = true; _lastFrame = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += OnFrame;
    }
    private void OnFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp(); var dt = Math.Clamp((now - _lastFrame) / (double)Stopwatch.Frequency, 0, .05); _lastFrame = now;
        _mechanics.Advance(dt); Paint();
        if (!_mechanics.IsMoving) StopMotion();
    }
    private void Paint() => LeverTravel.Y = -28 * (_mechanics.Position - 1);
    private void StopMotion() { if (!_animating) return; CompositionTarget.Rendering -= OnFrame; _animating = false; }
}
