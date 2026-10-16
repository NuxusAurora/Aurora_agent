using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private AgentVariantPreferences _variants = new();
    private bool _variantInitialized;
    private ClockGroup? _variantClock;
    private int _variantMotionGeneration;
    private bool _exitToLightAfterRequest;
    private bool _exitToLightAnimate;
    private UIElement[] VariantRays => [UpperRightRay, BottomRay, UpperLeftRay];
    private ScaleTransform[] VariantScales => [UpperRightVariantScale, BottomVariantScale, UpperLeftVariantScale];
    internal AgentVariant SelectedVariant => _variants.Current;
    internal bool IsVariantTransitioning => _variantClock is not null || IsVariantSizeTransitioning;
    internal bool VariantMotionClean => _variantClock is null && !IsVariantSizeTransitioning && !VariantRotation.HasAnimatedProperties && VariantRotation.Angle == 0
        && VariantRays.All(ray => !ray.HasAnimatedProperties && ray.Opacity == 1)
        && VariantScales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1);
    private double MarkRestingInterval => SelectedVariant == AgentVariant.Pro ? 60 : 120;

    private void InitializeAgentVariant(AgentVariantPreferences? variants)
    {
        _variants = variants ?? new();
        _variantInitialized = true;
        RefreshAgentVariant();
        Closed += (_, _) => StopVariantMotion();
    }

    private void Variant_OnChecked(object sender, RoutedEventArgs e)
    {
        if (!_variantInitialized) return;
        var target = sender == ProVariant ? AgentVariant.Pro : AgentVariant.Light;
        SelectAgentVariant(target, SystemParameters.ClientAreaAnimation);
    }

    internal void SelectAgentVariant(AgentVariant target, bool animate)
    {
        CompleteStartupMotion(false);
        DismissStartupWelcome();
        if (target == SelectedVariant) return;
        if (IsBusy || AnyRequestRunning) { RefreshAgentVariant(); return; }
        try
        {
            var publishMode = PrepareAgentMode(target);
            _variants.Select(target);
            publishMode?.Invoke();
            StopTypingMotion();
            StopMessageMotion();
            ResetMark();
            StartVariantMotion(animate);
            ApplyVariantWindowSize(animate);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { ShowExternalError("暂时无法切换模式；当前记录保留，请稍后再试。"); }
        RefreshAgentVariant();
        QueueMessageRefresh();
    }

    internal void ExitProToLight(bool animate)
    {
        if (SelectedVariant != AgentVariant.Pro) return;
        if (_request is not null)
        {
            _exitToLightAfterRequest = true;
            _exitToLightAnimate |= animate;
            _queuedSteering.Clear();
            Status.Text = "正在返回 Light…";
            _request.Cancel();
            return;
        }
        SelectAgentVariant(AgentVariant.Light, animate);
    }

    private void RefreshAgentVariant()
    {
        RefreshProSend();
        LightVariant.IsChecked = SelectedVariant == AgentVariant.Light;
        ProVariant.IsChecked = SelectedVariant == AgentVariant.Pro;
        LightVariant.IsEnabled = ProVariant.IsEnabled = !IsBusy && !AnyRequestRunning;
        RefreshGatewayConnection();
        RefreshMoreFunctions();
        // The request clock takes priority; no delayed switch callback may restore it.
        if (IsBusy && IsVariantTransitioning) StopVariantMotion();
        if (!IsVariantTransitioning) SetVariantShape();
        AutomationProperties.SetName(AgentMark, SelectedVariant == AgentVariant.Pro ? "Aurora-pro" : "Aurora-light");
    }

    private void SetVariantShape()
    {
        var visibility = SelectedVariant == AgentVariant.Pro ? Visibility.Visible : Visibility.Collapsed;
        UpperRightRay.Visibility = BottomRay.Visibility = UpperLeftRay.Visibility = visibility;
    }

    private void StartVariantMotion(bool animate)
    {
        // Capture the displayed values before removing the previous clock, so rapid
        // reversal joins the current frame rather than flashing the completed shape.
        var from = VariantRotation.Angle;
        var rays = VariantRays;
        var scales = VariantScales;
        var growth = rays.Select(ray => ray.Visibility == Visibility.Visible ? ray.Opacity : 0).ToArray();
        StopVariantMotion();
        if (!animate) return;
        var generation = _variantMotionGeneration;
        var pro = SelectedVariant == AgentVariant.Pro;
        var target = pro ? (Math.Floor(from / 360) + 1) * 360 : (Math.Ceiling(from / 360) - 1) * 360;
        var duration = TimeSpan.FromMilliseconds(800);
        var timeline = new ParallelTimeline { Duration = duration };
        timeline.Children.Add(new DoubleAnimation(from, target, duration)
        { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        for (var i = 0; i < rays.Length; i++)
        {
            // First spin the existing rays; the three new ones then grow in sequence.
            var delay = TimeSpan.FromMilliseconds(300 + i * 40);
            var end = TimeSpan.FromMilliseconds(650 + i * 45);
            var change = new DoubleAnimationUsingKeyFrames { Duration = duration };
            change.KeyFrames.Add(new LinearDoubleKeyFrame(growth[i], KeyTime.FromTimeSpan(TimeSpan.Zero)));
            change.KeyFrames.Add(new LinearDoubleKeyFrame(growth[i], KeyTime.FromTimeSpan(delay)));
            change.KeyFrames.Add(new SplineDoubleKeyFrame(pro ? 1 : 0, KeyTime.FromTimeSpan(end), new KeySpline(0.2, 0, 0.2, 1)));
            timeline.Children.Add(change);
            rays[i].Visibility = Visibility.Visible;
        }
        timeline.Completed += (_, _) =>
        {
            if (generation != _variantMotionGeneration) return;
            StopVariantMotion();
            QueueMessageRefresh();
        };
        Timeline.SetDesiredFrameRate(timeline, 60);
        _variantClock = (ClockGroup)timeline.CreateClock(true);
        VariantRotation.ApplyAnimationClock(RotateTransform.AngleProperty, (AnimationClock)_variantClock.Children[0]);
        for (var i = 0; i < rays.Length; i++)
        {
            var clock = (AnimationClock)_variantClock.Children[i + 1];
            rays[i].ApplyAnimationClock(UIElement.OpacityProperty, clock);
            scales[i].ApplyAnimationClock(ScaleTransform.ScaleXProperty, clock);
            scales[i].ApplyAnimationClock(ScaleTransform.ScaleYProperty, clock);
        }
        _variantClock.Controller?.Begin();
    }

    private void StopVariantMotion()
    {
        ++_variantMotionGeneration;
        _variantClock?.Controller?.Remove(); _variantClock = null;
        VariantRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        VariantRotation.Angle = 0;
        foreach (var ray in VariantRays) { ray.BeginAnimation(UIElement.OpacityProperty, null); ray.Opacity = 1; }
        foreach (var scale in VariantScales)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = scale.ScaleY = 1;
        }
        SetVariantShape();
    }
}
