using System.Windows;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private Func<CancellationToken, Task<ClientRelease?>>? _checkUpdateAvailability;
    private CancellationTokenSource? _updateAvailabilityLifetime;
    private ClientRelease? _availableUpdate;
    private bool _checkingUpdateAvailability;
    private double AccountActionsWidth => _availableUpdate is null ? 36 : 74;

    private void InitializeUpdateAvailability()
    {
        foreach (var view in new[] { ProjectBrowser.Account, LightAccountTop, LightAccountCompact })
            view.QuickUpdateRequested += () => OpenUpdateWindow(_availableUpdate);
        Loaded += (_, _) => { if (_updateAvailabilityLifetime is not null) _ = ObserveUpdateAvailabilityAsync(_updateAvailabilityLifetime.Token); };
        Closed += (_, _) =>
        {
            _updateAvailabilityLifetime?.Cancel(); _updateAvailabilityLifetime?.Dispose();
            _updateAvailabilityLifetime = null; _checkUpdateAvailability = null; _availableUpdate = null;
        };
    }

    internal void BindUpdateAvailability(Func<CancellationToken, Task<ClientRelease?>> check)
    {
        if (_updateAvailabilityLifetime is not null) throw new InvalidOperationException("更新检查已绑定");
        _checkUpdateAvailability = check;
        _updateAvailabilityLifetime = new();
        if (IsLoaded) _ = ObserveUpdateAvailabilityAsync(_updateAvailabilityLifetime.Token);
    }

    private async Task ObserveUpdateAvailabilityAsync(CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                await RefreshUpdateAvailabilityAsync(cancellation);
                await Task.Delay(TimeSpan.FromMinutes(30), cancellation);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }

    internal async Task RefreshUpdateAvailabilityAsync(CancellationToken cancellation = default)
    {
        if (_messageClosed || _checkingUpdateAvailability || _checkUpdateAvailability is null || _updateAvailabilityLifetime is null) return;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _updateAvailabilityLifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        _checkingUpdateAvailability = true;
        try
        {
            var release = await _checkUpdateAvailability(deadline.Token);
            if (!_messageClosed && !deadline.IsCancellationRequested) PublishUpdateAvailability(release);
        }
        // A failed background metadata query must not interrupt chat or erase a known update.
        catch (Exception) { }
        finally { _checkingUpdateAvailability = false; }
    }

    private void PublishUpdateAvailability(ClientRelease? release)
    {
        if (_messageClosed) return;
        _availableUpdate = release;
        RefreshMoreFunctions();
        RefreshProLayout();
    }

    private void RefreshQuickUpdate()
    {
        var enabled = _createUpdateWindow is not null && !IsBusy && !AnyRequestRunning && _connectionWindow is null
            && _personalizationWindow is null && _updateWindow is null && !_applicationActionPending;
        foreach (var view in new[] { ProjectBrowser.Account, LightAccountTop, LightAccountCompact })
            view.UpdateAvailability(_availableUpdate?.Version, enabled);
    }
}
