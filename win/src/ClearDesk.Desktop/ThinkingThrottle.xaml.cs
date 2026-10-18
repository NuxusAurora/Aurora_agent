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
    private GearEngagementSound? _sound;
    internal event Action<int>? GearSelected;
    internal event Action<int>? GearEngaged;
    internal int EngagementCount { get; private set; }
    internal int SoundPlayCount { get; private set; }
    internal bool SoundReady => _sound is not null;
    internal double Position => _mechanics.Position;
    internal bool IsAnimating => _animating;
    internal int SelectedGear => _selected;
    internal double DetentSpacing => Math.Max(1, (Gate.ActualHeight - 32) / 3);
    internal double DetentY(int gear) => 16 + DetentSpacing * (4 - gear);
    private double DragTravel => Math.Max(38, DetentSpacing * 1.08);
    internal static double DegreesPerSecond(int gear) => gear switch { 1 => 45, 2 => 90, 3 => 150, 4 => 240, _ => 0 };
    private bool Animate => SystemParameters.ClientAreaAnimation && IsLoaded;
    public ThinkingThrottle()
    {
        InitializeComponent(); RefreshLabels(); Paint();
        _mechanics.Engaged += OnEngaged;
        Gate.SizeChanged += (_, _) => Paint();
        Unloaded += (_, _) => ReleaseFeedback();
        Loaded += (_, _) => { _sound ??= new(); _mechanics.Select(_selected, false); Paint(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) ReleaseFeedback(); else if (IsLoaded) _sound ??= new(); };
        IsKeyboardFocusWithinChanged += (_, _) => Housing.BorderBrush = new SolidColorBrush(IsKeyboardFocusWithin ? Colors.Coral : Color.FromRgb(80, 81, 85));
    }
    internal void Synchronize(int selected, bool running)
    {
        _ = ThinkingPreferences.EffortFor(selected);
        _selected = selected; _running = running; RefreshLabels();
        if (_mechanics.Gear != selected) _mechanics.Select(selected, false);
        RefreshMotion();
    }
    internal void SelectGear(int gear)
    {
        _ = ThinkingPreferences.EffortFor(gear);
        _mechanics.Select(gear, true); PublishSelection(); RefreshMotion();
    }
    private void PublishSelection()
    {
        GearSelected?.Invoke(_mechanics.Gear);
        // The owner persists before acknowledging. A failed save restores the old gear.
        if (_mechanics.Gear != _selected) _mechanics.Select(_selected, false);
        RefreshLabels();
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
        if (_moved && _mechanics.DragTo(_dragStartGear + delta / DragTravel, true)) PublishSelection();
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
        // A tap only focuses the gate. Changing gears requires a deliberate push.
        RefreshMotion();
    }
    private void OnCaptureLost(object sender, MouseEventArgs e)
    { if (_dragging) { _dragging = false; _mechanics.EndDrag(Animate); RefreshMotion(); } }
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var gear = e.Key switch { Key.Up or Key.Right => Math.Min(4, _selected + 1), Key.Down or Key.Left => Math.Max(1, _selected - 1), Key.Home => 1, Key.End => 4, _ => -1 };
        if (gear < 0) return; if (!e.IsRepeat) SelectGear(gear); e.Handled = true;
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
        if (!Animate && _mechanics.IsMoving) _mechanics.EngageImmediately();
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
    private void Paint()
    {
        TextBlock[] labels = [Gear1, Gear2, Gear3, Gear4];
        System.Windows.Shapes.Line[] ticks = [Tick1, Tick2, Tick3, Tick4];
        for (var i = 0; i < labels.Length; i++)
        { var y = DetentY(i + 1); Canvas.SetTop(labels[i], y - 7); ticks[i].Y1 = ticks[i].Y2 = y; }
        TrackBed.Height = DetentSpacing * 3 + 16;
        LeverTravel.Y = Math.Clamp(16 + DetentSpacing * (4 - _mechanics.Position) - 12, 2, Math.Max(2, Gate.ActualHeight - 26));
    }
    private void OnEngaged(int gear)
    {
        Paint(); // Seat, sound command and mark update share this rendering turn.
        if (!IsLoaded || !IsVisible) return;
        EngagementCount++;
        if (_sound?.Play() == true) SoundPlayCount++;
        GearEngaged?.Invoke(gear);
    }
    private void ReleaseFeedback()
    {
        _dragging = false; Gate.ReleaseMouseCapture(); _mechanics.FinishImmediately(); StopMotion(); Paint();
        _sound?.Dispose(); _sound = null;
    }
    private void StopMotion() { if (!_animating) return; CompositionTarget.Rendering -= OnFrame; _animating = false; }
}
