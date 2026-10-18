using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ThinkingPreferences _thinkingPreferences = new();
    private ThinkingPreferences ActiveThinkingPreferences => _projectHub?.Active.Thinking ?? _thinkingPreferences;
    private bool _throttleCollapsed;
    private bool _gearSpinAttached;
    private long _gearSpinFrame;
    private double _gearSpinSpeed;
    private double _gearSpinPhase;
    private double _gearSpinTarget;
    internal double ThinkingSpinSpeed => _gearSpinSpeed;
    internal void BindThinkingPreferences(ThinkingPreferences preferences)
    { _thinkingPreferences = preferences; Throttle.Synchronize(ActiveThinkingPreferences.Gear, ProRequestRunning); }
    private void InitializeThinkingThrottle()
    {
        Throttle.GearSelected += gear =>
        {
            var preferences = ActiveThinkingPreferences;
            try { preferences.Select(gear); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            { ShowExternalError("思考档位未保存：" + error.Message); }
            finally { Throttle.Synchronize(preferences.Gear, ProRequestRunning); }
        };
        Throttle.GearEngaged += GearEngaged;
        Throttle.IsVisibleChanged += (_, _) => { if (!Throttle.IsVisible) StopGearFeedback(false); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopGearFeedback(false); };
    }
    private void StartGearSpin(double angle, double initialSpeed)
    {
        StopGearSpin();
        ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty, null); ThinkingRotation.Angle = angle;
        if (!SystemParameters.ClientAreaAnimation) { AgentMark.Opacity = .55; return; }
        _gearSpinTarget = ThinkingThrottle.DegreesPerSecond(ActiveThinkingPreferences.Gear);
        _gearSpinSpeed = initialSpeed; _gearSpinPhase = 0; _gearSpinFrame = Stopwatch.GetTimestamp();
        _gearSpinAttached = true; CompositionTarget.Rendering += GearSpinFrame;
    }
    private void GearSpinFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp(); var dt = Math.Clamp((now - _gearSpinFrame) / (double)Stopwatch.Frequency, 0, .05); _gearSpinFrame = now;
        var target = _gearSpinTarget;
        _gearSpinSpeed += (target - _gearSpinSpeed) * (1 - Math.Exp(-dt / .3));
        if (target == 0 && _gearSpinSpeed < .05) _gearSpinSpeed = 0;
        _gearSpinPhase += dt * 2 * Math.PI / 2.4;
        ThinkingRotation.Angle += _gearSpinSpeed * (1 - .5 * Math.Cos(_gearSpinPhase)) * dt;
        var scale = target == 0 ? 1 : .86 + .14 * Math.Cos(_gearSpinPhase);
        foreach (var part in MarkScales) part.ScaleX = part.ScaleY = scale;
    }
    private void StopGearSpin()
    { if (_gearSpinAttached) { CompositionTarget.Rendering -= GearSpinFrame; _gearSpinAttached = false; } _gearSpinSpeed = 0; }
    private void ThrottleToggle_OnClick(object sender, RoutedEventArgs e)
    {
        _throttleCollapsed = !_throttleCollapsed;
        RefreshProLayout(); QueueMessageRefresh();
    }
}
