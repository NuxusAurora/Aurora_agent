using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private bool _gearFeedbackAttached;
    private long _gearFeedbackFrame;
    private double _gearFeedbackRemaining;
    internal double GearFeedbackSpeed { get; private set; }
    private void GearEngaged(int gear)
    {
        if (_messageClosed || !IsVisible || !SystemParameters.ClientAreaAnimation) return;
        var speed = ThinkingThrottle.DegreesPerSecond(gear);
        if (IsThinking && _gearSpinAttached)
        {
            // Switch at the physical impact, including each intermediate tooth.
            _gearSpinTarget = _gearSpinSpeed = speed; _gearSpinPhase = Math.PI / 2;
            return;
        }
        StopGearFeedback(false);
        GearFeedbackSpeed = speed; _gearFeedbackRemaining = MarkRestingInterval;
        // The first movement is presented in the same frame as the latch hit.
        StepGearFeedback(1d / 60);
        _gearFeedbackFrame = Stopwatch.GetTimestamp(); _gearFeedbackAttached = true;
        CompositionTarget.Rendering += GearFeedbackFrame;
    }
    private void GearFeedbackFrame(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var dt = Math.Clamp((now - _gearFeedbackFrame) / (double)Stopwatch.Frequency, 0, .05); _gearFeedbackFrame = now;
        StepGearFeedback(dt);
        if (_gearFeedbackRemaining <= .00001) StopGearFeedback(false);
    }
    private void StepGearFeedback(double seconds)
    {
        var turn = Math.Min(_gearFeedbackRemaining, GearFeedbackSpeed * seconds);
        GearFeedbackRotation.Angle = (GearFeedbackRotation.Angle + turn) % 360;
        _gearFeedbackRemaining -= turn;
    }
    private void StopGearFeedback(bool reset)
    {
        if (_gearFeedbackAttached) CompositionTarget.Rendering -= GearFeedbackFrame;
        _gearFeedbackAttached = false; GearFeedbackSpeed = 0; _gearFeedbackRemaining = 0;
        if (reset) GearFeedbackRotation.Angle = 0;
    }
}
