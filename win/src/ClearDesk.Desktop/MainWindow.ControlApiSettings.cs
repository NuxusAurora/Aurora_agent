using System.ComponentModel;
using System.Windows;
namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private LocalControlApiController? _localControlApi;
    private ControlApiWindow? _controlApiWindow;
    private bool _stoppingControlApi, _controlApiStopped;
    internal void BindControlApi(LocalControlApiController controller)
    {
        _localControlApi=controller; ControlApiSettings.IsEnabled=true;
        Closed+=(_,_)=>{ _controlApiWindow?.Close(); _localControlApi=null; };
    }
    private void ControlApi_OnClick(object sender, RoutedEventArgs e)
    {
        if (_localControlApi is null || _messageClosed) return;
        if (_controlApiWindow is not null) { _controlApiWindow.Activate(); return; }
        var window=new ControlApiWindow(_localControlApi) { Owner=this }; _controlApiWindow=window;
        window.Closed+=(_,_)=>{ if(ReferenceEquals(_controlApiWindow,window)) _controlApiWindow=null; }; window.Show();
    }
    private bool BeginControlApiClose(CancelEventArgs args)
    {
        if (_localControlApi is null || _controlApiStopped) return false;
        args.Cancel=true;
        if (!_stoppingControlApi) { _stoppingControlApi=true; _=StopThenCloseAsync(); }
        return true;
    }
    private async Task StopThenCloseAsync()
    {
        try { await _localControlApi!.StopAsync(); _controlApiStopped=true; }
        catch { _stoppingControlApi=false; ShowExternalError("API 操作尚未停止，请稍后退出。"); return; }
        await Dispatcher.InvokeAsync(()=>Close(), System.Windows.Threading.DispatcherPriority.Background);
    }
}
