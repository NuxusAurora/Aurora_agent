using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

// Optional launch presentation; account, request and conversation state keep their owners.
public partial class MainWindow
{
    private StartupGreetingPreferences? _startupPreferences;
    private Action<double>? _startupReveal;
    private DispatcherTimer? _startupTimer;
    private long _startupStarted;
    private bool _startupPrepared, _startupClosed, _welcomeVisible;
    private double _startupFromTranslation;
    internal bool IsStartupAnimating => _startupPrepared;
    internal double PresentedWidth { get; private set; } = 360;
    internal bool StartupMotionClean => !_startupPrepared && _startupTimer is null
        && StartupTranslation.X == 0 && StartupRotation.Angle == 0;

    internal void PrepareStartup(StartupGreetingPreferences preferences, string? username)
    {
        if (_startupPreferences is not null || _messageClosed) return;
        _startupPreferences = preferences;
        WelcomeText.Text = preferences.Greeting(username);
        _startupPrepared = true;
        _startupFromTranslation = Width - 55;
        ChatSurface.Background = ChatSurface.BorderBrush = Brushes.Transparent;
        StartupSurface.Visibility = Visibility.Visible;
        Request.TextChanged += StartupTextChanged;
        Request.PreviewMouseDown += StartupInputPressed;
        IsVisibleChanged += StartupVisibilityChanged;
        SystemParameters.StaticPropertyChanged += StartupSystemChanged;
        Closed += (_, _) => CloseStartupMotion();
        ApplyStartupFrame(0);
    }

    internal void StartStartup(Action<double> reveal, bool? animate = null)
    {
        if (!_startupPrepared || _startupClosed) return;
        _startupReveal = reveal;
        if (!(animate ?? SystemParameters.ClientAreaAnimation)) { CompleteStartupMotion(); return; }
        _startupStarted = Stopwatch.GetTimestamp();
        ApplyStartupFrame(0);
        _startupTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromSeconds(1d / 60) };
        _startupTimer.Tick += StartupTick;
        _startupTimer.Start();
    }

    private void StartupTick(object? sender, EventArgs e)
    {
        if (sender != _startupTimer || _startupClosed) return;
        try
        {
            // Hold the sphere briefly, then reveal leftward with a single eased turn.
            var elapsed = Stopwatch.GetElapsedTime(_startupStarted).TotalMilliseconds;
            var progress = Math.Clamp((elapsed - 180) / 820, 0, 1);
            ApplyStartupFrame(progress);
            if (progress >= 1) CompleteStartupMotion();
        }
        catch (Exception error)
        {
            StopStartupTimer();
            CompleteStartupMotion(false);
            ShowExternalError("启动动画无法显示：" + error.Message);
        }
    }

    private void ApplyStartupFrame(double progress)
    {
        var eased = progress * progress * (3 - 2 * progress);
        StartupSurface.Width = 32 + (Width - 44) * eased;
        PresentedWidth = StartupSurface.Width + 12;
        StartupTranslation.X = _startupFromTranslation * (1 - eased);
        StartupRotation.Angle = -360 * eased;
        Request.Opacity = FeedbackScroll.Opacity = 0;
        _startupReveal?.Invoke(PresentedWidth);
    }

    internal void CompleteStartupMotion(bool showGreeting = true)
    {
        if (!_startupPrepared) return;
        _startupPrepared = false;
        StopStartupTimer();
        StartupTranslation.X = StartupRotation.Angle = 0;
        PresentedWidth = Width;
        StartupSurface.Visibility = Visibility.Collapsed;
        ChatSurface.SetResourceReference(Border.BackgroundProperty, "InputSurface");
        ChatSurface.SetResourceReference(Border.BorderBrushProperty, "InputStroke");
        Request.Opacity = FeedbackScroll.Opacity = 1;
        _welcomeVisible = showGreeting && Request.Text.Length == 0;
        if (IsVisible && !_messageClosed)
        {
            try { _startupReveal?.Invoke(PresentedWidth); }
            catch (Exception error) { _welcomeVisible = false; ShowExternalError("启动区域无法恢复：" + error.Message); }
        }
        if (_welcomeVisible)
        {
            try { _startupPreferences?.MarkPresented(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { _welcomeVisible = false; ShowExternalError("暂时无法保存欢迎记录。"); }
        }
        RefreshStartupWelcome();
        QueueMessageRefresh();
    }

    private void DismissStartupWelcome()
    {
        _welcomeVisible = false;
        RefreshStartupWelcome();
    }

    private void RefreshStartupWelcome()
    {
        if (WelcomeText is null) return;
        var visible = _welcomeVisible && !_startupPrepared && !_startupClosed
            && Request.Text.Length == 0 && !_historyExpanded;
        WelcomeText.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!_startupPrepared) FeedbackScroll.Opacity = visible ? 0 : 1;
        if (visible) Request.CaretBrush = Brushes.Transparent;
    }

    private void StartupTextChanged(object sender, TextChangedEventArgs e)
    {
        if (Request.Text.Length == 0) return;
        CompleteStartupMotion(false);
        DismissStartupWelcome();
    }
    private void StartupInputPressed(object sender, MouseButtonEventArgs e)
    { CompleteStartupMotion(false); DismissStartupWelcome(); QueueMessageRefresh(); }
    private void StartupVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) { CompleteStartupMotion(false); DismissStartupWelcome(); }
        else if (!_startupPrepared && !_startupClosed)
        {
            // Hide interrupts without writing to an invisible host. Restore the
            // retained native clip when that same window becomes visible again.
            try { _startupReveal?.Invoke(PresentedWidth); }
            catch (Exception error) { ShowExternalError("启动区域无法恢复：" + error.Message); }
        }
    }
    private void StartupSystemChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) && !SystemParameters.ClientAreaAnimation) CompleteStartupMotion(); }

    private void StopStartupTimer()
    {
        if (_startupTimer is not { } timer) return;
        timer.Stop(); timer.Tick -= StartupTick; _startupTimer = null;
    }
    private void CloseStartupMotion()
    {
        _startupClosed = true;
        StopStartupTimer(); _startupReveal = null;
        CompleteStartupMotion(false);
        DismissStartupWelcome();
        Request.TextChanged -= StartupTextChanged;
        Request.PreviewMouseDown -= StartupInputPressed;
        IsVisibleChanged -= StartupVisibilityChanged;
        SystemParameters.StaticPropertyChanged -= StartupSystemChanged;
        _startupPreferences = null;
    }
}
