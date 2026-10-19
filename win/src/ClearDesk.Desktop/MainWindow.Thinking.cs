using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace ClearDesk.Desktop;
public partial class MainWindow
{
    private bool _thinkingSpinAttached;
    private long _thinkingSpinFrame;
    private double _thinkingSpinSpeed, _thinkingSpinPhase, _thinkingSpinTarget;
    internal double ThinkingSpinSpeed => _thinkingSpinSpeed;
    private void StartThinkingSpin(double angle, double initialSpeed)
    {
        StopThinkingSpin();
        ThinkingRotation.BeginAnimation(RotateTransform.AngleProperty, null); ThinkingRotation.Angle = angle;
        if (!SystemParameters.ClientAreaAnimation) { AgentMark.Opacity = .55; return; }
        _thinkingSpinTarget = 150;
        _thinkingSpinSpeed = initialSpeed; _thinkingSpinPhase = 0; _thinkingSpinFrame = Stopwatch.GetTimestamp();
        _thinkingSpinAttached = true; CompositionTarget.Rendering += ThinkingSpinFrame;
    }
    private void ThinkingSpinFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp(); var dt = Math.Clamp((now - _thinkingSpinFrame) / (double)Stopwatch.Frequency, 0, .05); _thinkingSpinFrame = now;
        var target = _thinkingSpinTarget;
        _thinkingSpinSpeed += (target - _thinkingSpinSpeed) * (1 - Math.Exp(-dt / .3));
        if (target == 0 && _thinkingSpinSpeed < .05) _thinkingSpinSpeed = 0;
        _thinkingSpinPhase += dt * 2 * Math.PI / 2.4;
        ThinkingRotation.Angle += _thinkingSpinSpeed * (1 - .5 * Math.Cos(_thinkingSpinPhase)) * dt;
        var scale = target == 0 ? 1 : .86 + .14 * Math.Cos(_thinkingSpinPhase);
        foreach (var part in MarkScales) part.ScaleX = part.ScaleY = scale;
    }
    private void StopThinkingSpin()
    { if (_thinkingSpinAttached) { CompositionTarget.Rendering -= ThinkingSpinFrame; _thinkingSpinAttached = false; } _thinkingSpinSpeed = 0; }
}
