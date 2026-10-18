using System.Windows;
using Aurora.Recovery;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private RecoveryJournal? _recovery;
    private string? _recoveryDataRoot;
    private Action? _reloadRecovery;
    private bool _recoveryOpen;
    private bool _closeAfterRecovery;
    private RecoveryWindow? _recoveryWindow;
    internal void BindRecovery(RecoveryJournal recovery, string dataRoot, Action reload)
    {
        _recovery = recovery; _recoveryDataRoot = dataRoot; _reloadRecovery = reload;
        RecoveryMenu.IsEnabled = RecoverySettings.IsEnabled = true;
        Closed += (_, _) => { _recoveryWindow?.Close(); _recovery = null; _reloadRecovery = null; };
    }
    private void Recovery_OnClick(object sender, RoutedEventArgs e) => OpenRecovery();
    private bool OpenRecovery(bool throwOnFailure = false)
    {
        if (_recoveryWindow is not null) { _recoveryWindow.Activate(); return false; }
        if (IsBusy || AnyRequestRunning || _connectionWindow is not null || _recovery is null || _reloadRecovery is null) { ShowExternalError("请等当前操作结束后再打开恢复。"); return false; }
        try
        {
            var settings = GatewaySettings.Load(_recoveryDataRoot!);
            var shouldReload = false;
            var dialog = new RecoveryWindow(_recovery, settings?.Username, () => shouldReload = true);
            _recoveryWindow = dialog; _recoveryOpen = true; dialog.Owner = this;
            try { dialog.ShowDialog(); }
            finally
            {
                _recoveryWindow = null; _recoveryOpen = false;
                // Finish the modal/Closing stack before shutting down and releasing the journal.
                _ = Dispatcher.BeginInvoke(new Action(() => { if (_closeAfterRecovery) Close(); else if (shouldReload) _reloadRecovery?.Invoke(); }));
            }
            return true;
        }
        catch (Exception error) { if (throwOnFailure) throw; ShowExternalError("无法打开恢复：" + error.Message); return false; }
    }
}
