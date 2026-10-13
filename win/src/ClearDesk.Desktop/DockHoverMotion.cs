using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ClearDesk.Desktop;

// Owns only the visual transform. The input rectangle and layout never move.
internal sealed class DockHoverMotion : IDisposable
{
    private readonly Func<bool> _animate;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TranslateTransform _lift = new();
    private int _generation;
    private bool _active;
    internal DockHoverMotion(Border visual, Func<bool> animate)
    {
        _animate = animate;
        visual.RenderTransformOrigin = new(0.5, 0.5);
        visual.RenderTransform = new TransformGroup { Children = { _scale, _lift } };
    }
    internal void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active; var generation = ++_generation;
        var duration = TimeSpan.FromMilliseconds(active ? 160 : 180);
        var animate = _animate();
        Transition(_scale, ScaleTransform.ScaleXProperty, active ? 1.12 : 1, duration, animate, generation);
        Transition(_scale, ScaleTransform.ScaleYProperty, active ? 1.12 : 1, duration, animate, generation);
        Transition(_lift, TranslateTransform.YProperty, active ? -3 : 0, duration, animate, generation);
    }
    private void Transition(Animatable target, DependencyProperty property, double value, TimeSpan duration, bool animate, int generation)
    {
        var from = (double)target.GetValue(property);
        target.BeginAnimation(property, null);
        if (!animate || Math.Abs(from - value) < 0.0001) { target.SetValue(property, value); return; }
        // WPF evaluates a new clock on its next render tick. Keep the current
        // value underneath it so a rapid reversal cannot flash the destination.
        target.SetValue(property, from);
        var animation = new DoubleAnimation(from, value, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.HoldEnd
        };
        animation.Completed += (_, _) =>
        {
            if (generation != _generation) return;
            target.SetValue(property, value); target.BeginAnimation(property, null);
        };
        target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }
    public void Dispose()
    {
        _generation++; _active = false;
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _lift.BeginAnimation(TranslateTransform.YProperty, null);
        _scale.ScaleX = _scale.ScaleY = 1; _lift.Y = 0;
    }
}
