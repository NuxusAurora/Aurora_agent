using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

// Only event timing and presentation state. Never reads input text or credentials.
public partial class MainWindow
{
    private DispatcherTimer? _typingTimer;
    private readonly Stopwatch _typingTime = Stopwatch.StartNew();
    private double? _typingLastInput;
    private double? _typingEditIntent;
    private double _typingLastFrame, _typingRate, _typingSpeed;
    private (double From, double Target, double Speed, double Duration, double Elapsed)? _typingCoast;
    private bool _typingClosed;
    internal bool TypingMotionClean => _typingTimer is null && _typingCoast is null && TypingRotation.Angle == 0;
    internal double TypingSpeed => _typingSpeed;

    private void InitializeTypingMotion()
    {
        Request.TextChanged += TypingTextChanged;
        Request.PreviewTextInput += TypingInputIntent;
        Request.PreviewKeyDown += TypingKeyIntent;
        CommandManager.AddPreviewExecutedHandler(Request, TypingCommandIntent);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(Request, TypingCompositionUpdated);
        Request.LostKeyboardFocus += TypingFocusLost;
        IsVisibleChanged += TypingVisibilityChanged;
        SystemParameters.StaticPropertyChanged += TypingSystemChanged;
        Closed += (_, _) => CloseTypingMotion();
    }

    private void TypingTextChanged(object sender, TextChangedEventArgs e)
    {
        // TextChanged also fires for assignments. Require a preceding user edit
        // event, without inspecting its text, composition data or clipboard.
        var intent = _typingEditIntent;
        _typingEditIntent = null;
        if (intent is null || _typingTime.Elapsed.TotalMilliseconds - intent > 100) return;
        NotifyTypingInput();
    }

    private void TypingInputIntent(object sender, TextCompositionEventArgs e) => _typingEditIntent = _typingTime.Elapsed.TotalMilliseconds;
    private void TypingKeyIntent(object sender, KeyEventArgs e)
    { if (e.Key is Key.Back or Key.Delete) _typingEditIntent = _typingTime.Elapsed.TotalMilliseconds; }
    private void TypingCommandIntent(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste || e.Command == ApplicationCommands.Cut
            || e.Command == ApplicationCommands.Undo || e.Command == ApplicationCommands.Redo
            || e.Command == System.Windows.Documents.EditingCommands.Backspace
            || e.Command == System.Windows.Documents.EditingCommands.Delete)
            _typingEditIntent = _typingTime.Elapsed.TotalMilliseconds;
    }
    private void TypingCompositionUpdated(object sender, TextCompositionEventArgs e)
    { TypingInputIntent(sender, e); NotifyTypingInput(); }
    private void TypingFocusLost(object sender, KeyboardFocusChangedEventArgs e) => StopTypingMotion();
    private void TypingVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    { if (!IsVisible) StopTypingMotion(); }
    private void TypingSystemChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) StopTypingMotion(); }

    private bool CanAnimateTyping => !_typingClosed && IsVisible && Request.IsKeyboardFocusWithin
        && Request.IsEnabled && !Request.IsReadOnly && !IsBusy && !IsThinking
        && !IsVariantTransitioning && _messageClickClock is null && SystemParameters.ClientAreaAnimation;

    private void NotifyTypingInput()
    {
        if (!CanAnimateTyping) return;
        var now = _typingTime.Elapsed.TotalMilliseconds;
        var interval = _typingLastInput is { } previous ? now - previous : double.PositiveInfinity;
        // Merge duplicate composition/commit events and autofill bursts.
        if (interval < 12) return;
        _typingRate = interval > 1000 ? 3 : _typingRate * .6 + 1000 / Math.Max(70, interval) * .4;
        _typingLastInput = now;
        _typingCoast = null;
        StopMessageHint();
        if (_typingTimer is not null) return;
        _typingLastFrame = now;
        _typingTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromSeconds(1d / 60) };
        _typingTimer.Tick += TypingTick;
        _typingTimer.Start();
    }

    private void TypingTick(object? sender, EventArgs e)
    {
        if (!CanAnimateTyping) { StopTypingMotion(); return; }
        var now = _typingTime.Elapsed.TotalMilliseconds;
        var delta = Math.Clamp(now - _typingLastFrame, 0, 64) / 1000;
        _typingLastFrame = now;
        if (_typingCoast is null && now - _typingLastInput!.Value >= 180 && _typingSpeed > 0)
        {
            // Choose a forward symmetric pose while still moving. The braking
            // curve starts at the displayed speed and ends exactly at zero.
            var angle = TypingRotation.Angle;
            var upright = Math.Ceiling((angle + _typingSpeed * .35) / MarkRestingInterval) * MarkRestingInterval;
            _typingCoast = (angle, upright, _typingSpeed, 2 * (upright - angle) / _typingSpeed, 0);
        }
        if (_typingCoast is { } coast)
        {
            coast.Elapsed = Math.Min(coast.Duration, coast.Elapsed + delta);
            var progress = coast.Elapsed / coast.Duration;
            _typingSpeed = coast.Speed * (1 - progress);
            TypingRotation.Angle = (coast.From + (coast.Target - coast.From) * (2 * progress - progress * progress)) % 360;
            _typingCoast = coast;
            if (progress == 1) StopTypingMotion();
            return;
        }
        var target = Math.Clamp(_typingRate * 48, 96, 600);
        _typingSpeed += (target - _typingSpeed) * (1 - Math.Exp(-delta / (target > _typingSpeed ? .07 : .13)));
        TypingRotation.Angle = (TypingRotation.Angle + _typingSpeed * delta) % 360;
    }

    private void StopTypingMotion()
    {
        if (_typingTimer is { } timer) { timer.Stop(); timer.Tick -= TypingTick; _typingTimer = null; }
        _typingLastInput = null;
        _typingEditIntent = null;
        _typingRate = _typingSpeed = 0;
        _typingCoast = null;
        TypingRotation.Angle = 0;
        QueueMessageRefresh();
    }

    private void CloseTypingMotion()
    {
        _typingClosed = true;
        SystemParameters.StaticPropertyChanged -= TypingSystemChanged;
        Request.TextChanged -= TypingTextChanged;
        Request.PreviewTextInput -= TypingInputIntent;
        Request.PreviewKeyDown -= TypingKeyIntent;
        CommandManager.RemovePreviewExecutedHandler(Request, TypingCommandIntent);
        TextCompositionManager.RemovePreviewTextInputUpdateHandler(Request, TypingCompositionUpdated);
        Request.LostKeyboardFocus -= TypingFocusLost;
        IsVisibleChanged -= TypingVisibilityChanged;
        StopTypingMotion();
    }
}
