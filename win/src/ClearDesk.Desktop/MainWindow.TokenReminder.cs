using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Quota is server-owned. This surface owns only querying and the current dismissal.
public partial class MainWindow
{
    private Func<CancellationToken, Task<TokenInfo?>>? _readTokenReminder;
    private DispatcherTimer? _tokenReminderTimer;
    private CancellationTokenSource? _tokenReminderQuery;
    private int _tokenReminderGeneration;
    private TokenInfo? _tokenReminderQuota;
    private bool _tokenReminderDismissed;
    private Point? _tokenReminderAnchor;
    internal bool TokenReminderClean => _tokenReminderTimer is null && _tokenReminderQuery is null && _readTokenReminder is null && !TokenReminderPopup.IsOpen;

    internal void BindTokenReminder(Func<CancellationToken, Task<TokenInfo?>> read)
    {
        _readTokenReminder = read;
        _tokenReminderTimer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background,
            TokenReminder_OnTick, Dispatcher);
        Loaded += TokenReminder_OnLoaded;
        IsVisibleChanged += TokenReminder_OnVisibility;
        LocationChanged += TokenReminder_OnPosition;
        ChatSurface.SizeChanged += TokenReminder_OnSize;
        CompositionTarget.Rendering += TokenReminder_OnPosition;
        Closed += (_, _) => CloseTokenReminder();
        if (IsLoaded) _ = RefreshTokenReminderAsync();
    }
    private void TokenReminder_OnTick(object? sender, EventArgs e) => _ = RefreshTokenReminderAsync();
    private void TokenReminder_OnLoaded(object sender, RoutedEventArgs e) => _ = RefreshTokenReminderAsync();
    private void TokenReminder_OnVisibility(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) { _tokenReminderTimer?.Start(); _ = RefreshTokenReminderAsync(); }
        else { _tokenReminderTimer?.Stop(); CancelTokenReminderQuery(); TokenReminderPopup.IsOpen = false; }
    }
    private void TokenReminder_OnPosition(object? sender, EventArgs e) => RepositionTokenReminder();
    private void TokenReminder_OnSize(object sender, SizeChangedEventArgs e) => RepositionTokenReminder();
    private void CancelTokenReminderQuery()
    {
        ++_tokenReminderGeneration;
        var pending = _tokenReminderQuery; _tokenReminderQuery = null;
        pending?.Cancel(); // The async owner disposes its own source in finally.
    }
    internal void ResetTokenReminder()
    {
        CancelTokenReminderQuery(); _tokenReminderQuota = null; _tokenReminderDismissed = false;
        TokenReminderPopup.IsOpen = false; TokenReminderMenu.IsEnabled = false;
        _ = RefreshTokenReminderAsync();
    }
    internal async Task RefreshTokenReminderAsync()
    {
        if (_messageClosed || !IsLoaded || !IsVisible || _readTokenReminder is null || _tokenReminderQuery is not null) return;
        var generation = _tokenReminderGeneration;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        _tokenReminderQuery = deadline;
        try
        {
            var quota = await _readTokenReminder(deadline.Token);
            if (deadline.IsCancellationRequested || _messageClosed || generation != _tokenReminderGeneration || !IsVisible) return;
            PresentTokenReminder(quota);
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidOperationException or System.Net.Http.HttpRequestException or System.IO.IOException or System.Text.Json.JsonException)
        {
            // Never display a stale balance as fresh, or send background status into chat.
            if (!_messageClosed && generation == _tokenReminderGeneration) { TokenReminderPopup.IsOpen = false; TokenReminderMenu.IsEnabled = false; }
        }
        finally { if (ReferenceEquals(_tokenReminderQuery, deadline)) _tokenReminderQuery = null; }
    }
    internal void PresentTokenReminder(TokenInfo? quota)
    {
        if (_messageClosed) return;
        if (quota is null || quota.Revoked || quota.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _tokenReminderQuota = null; _tokenReminderDismissed = false;
            TokenReminderPopup.IsOpen = false; TokenReminderMenu.IsEnabled = false; return;
        }
        if (_tokenReminderQuota?.Id != quota.Id || _tokenReminderQuota.ReminderThreshold != quota.ReminderThreshold) _tokenReminderDismissed = false;
        _tokenReminderQuota = quota;
        // In-flight reservations are temporary, not a settled low-balance episode.
        if (quota.ReservedTokens != 0) return;
        var remaining = Math.Max(0, quota.TokenLimit - quota.UsedTokens);
        var low = quota.ReminderThreshold > 0 && remaining <= quota.ReminderThreshold;
        if (!low) _tokenReminderDismissed = false;
        TokenReminderTitle.Text = remaining == 0 ? "Token 额度已用尽" : "Token 额度提醒";
        TokenReminderText.Text = "剩余 " + remaining.ToString("N0", CultureInfo.GetCultureInfo("zh-CN")) + " Token";
        TokenReminderMenu.IsEnabled = low;
        TokenReminderPopup.IsOpen = IsVisible && low && !_tokenReminderDismissed;
        RepositionTokenReminder();
    }
    private void TokenReminderHide_OnClick(object sender, RoutedEventArgs e)
    { _tokenReminderDismissed = true; TokenReminderPopup.IsOpen = false; Request.Focus(); }
    private async void TokenReminderShow_OnClick(object sender, RoutedEventArgs e)
    {
        _tokenReminderDismissed = false;
        // Query fresh data; a stale snapshot cannot be explicitly reopened on network failure.
        await RefreshTokenReminderAsync();
    }
    internal void RepositionTokenReminder()
    {
        if (!TokenReminderPopup.IsOpen || !IsLoaded) return;
        var anchor = ChatSurface.PointToScreen(new Point(0, 0));
        if (anchor == _tokenReminderAnchor) return;
        _tokenReminderAnchor = anchor;
        TokenReminderPopup.HorizontalOffset = 8.01;
        TokenReminderPopup.HorizontalOffset = 8;
    }
    private void CloseTokenReminder()
    {
        CancelTokenReminderQuery();
        if (_tokenReminderTimer is { } timer) { timer.Stop(); timer.Tick -= TokenReminder_OnTick; _tokenReminderTimer = null; }
        Loaded -= TokenReminder_OnLoaded; IsVisibleChanged -= TokenReminder_OnVisibility; LocationChanged -= TokenReminder_OnPosition;
        ChatSurface.SizeChanged -= TokenReminder_OnSize;
        CompositionTarget.Rendering -= TokenReminder_OnPosition;
        _readTokenReminder = null; _tokenReminderQuota = null; TokenReminderPopup.IsOpen = false;
    }
}
