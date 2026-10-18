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
    internal double TrackTop => 44;
    internal double TrackBottom => Math.Max(TrackTop + 4, Gate.ActualHeight - 24);
    internal double DetentSpacing => (TrackBottom - TrackTop) / 4;
    internal double DetentY(int gear) => TrackBottom - DetentSpacing * gear;
    private double DragTravel => DetentSpacing;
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
        IsKeyboardFocusWithinChanged += (_, _) => RefreshLabels();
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
        string[] names = ["low", "medium", "high", "ultra"];
        Color[] colors = [Color.FromRgb(83, 240, 147), Color.FromRgb(83, 195, 255), Color.FromRgb(255, 200, 88), Color.FromRgb(255, 98, 75)];
        var accent = colors[_selected - 1];
        Rect[] scenes = [new(90, 1687, 330, 250), new(90, 1229, 330, 260), new(90, 780, 330, 255), new(90, 355, 330, 235)];
        var scene = new ImageBrush(((ImageBrush)Resources["Landscape"]).ImageSource)
        { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = scenes[_selected - 1], Stretch = Stretch.UniformToFill };
        scene.Freeze(); LandscapeBackdrop.Background = scene;
        LandscapeTint.Background = new SolidColorBrush(Color.FromArgb(105, (byte)(accent.R * .15), (byte)(accent.G * .15), (byte)(accent.B * .15)));
        Housing.BorderBrush = IsKeyboardFocusWithin ? Brushes.White : (Brush)Resources["Gold"];
        CurrentGearLabel.Text = names[_selected - 1];
        CurrentGearLabel.Foreground = new SolidColorBrush(accent);
        var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        fill.GradientStops.Add(new(Color.FromRgb((byte)(accent.R * .35), (byte)(accent.G * .35), (byte)(accent.B * .35)), 0));
        fill.GradientStops.Add(new(accent, .5)); fill.GradientStops.Add(new(accent, 1)); fill.Freeze();
        TrackFill.Fill = fill;
        Gem.Fill = new SolidColorBrush(accent);
        TrackFill.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = accent, BlurRadius = 8, ShadowDepth = 0, Opacity = .55 };
        Gem.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = accent, BlurRadius = 9, ShadowDepth = 0, Opacity = .8 };
        System.Windows.Shapes.Line[] ticks = [Tick1, Tick2, Tick3, Tick4];
        for (var i = 0; i < ticks.Length; i++)
        {
            var active = i + 1 == _selected;
            ticks[i].Stroke = new SolidColorBrush(active ? accent : Color.FromRgb(139, 112, 66));
        }
        var name = names[_selected - 1];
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
        System.Windows.Shapes.Line[] ticks = [Tick1, Tick2, Tick3, Tick4];
        for (var i = 0; i < ticks.Length; i++) ticks[i].Y1 = ticks[i].Y2 = DetentY(i + 1);
        var track = new StreamGeometry(); using (var pen = track.Open())
        {
            pen.BeginFigure(new Point(34, TrackTop - 8), true, true);
            pen.PolyLineTo([new Point(52, TrackTop - 8), new Point(60, TrackTop),
                new Point(60, TrackBottom), new Point(52, TrackBottom + 8),
                new Point(34, TrackBottom + 8), new Point(26, TrackBottom), new Point(26, TrackTop)], true, false);
        }
        track.Freeze(); TrackBed.Data = TrackRim.Data = track;
        var y = Math.Clamp(TrackBottom - DetentSpacing * _mechanics.Position, TrackTop, TrackBottom);
        TrackFill.Height = TrackBottom - y; Canvas.SetTop(TrackFill, y);
        Lever.Height = Grip.Height = Math.Clamp(((TrackBottom - TrackTop) * .25 + 20) / .728, 28, 116);
        Lever.Width = Grip.Width = Lever.Height * 856 / 1838;
        Canvas.SetLeft(Lever, 43 - Lever.Width * .516);
        var center = Lever.Height * .272;
        LeverTravel.Y = y - center;
        // The sprite socket is at 51.6% width and 27.2% height.
        var halfGem = Lever.Height * .045; var gemX = Lever.Width * .516; var gemHalfWidth = Lever.Width * .096;
        Gem.Data = Geometry.Parse(FormattableString.Invariant($"M {gemX},{center - halfGem} L {gemX + gemHalfWidth},{center} {gemX},{center + halfGem} {gemX - gemHalfWidth},{center} Z"));
        GemFacet.Data = Geometry.Parse(FormattableString.Invariant($"M {gemX},{center - halfGem} L {gemX},{center + halfGem} {gemX - gemHalfWidth},{center} Z"));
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
