using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ClearDesk.Desktop;

internal sealed class ControlApiWindow : Window
{
    private bool _refreshing, _changing;
    internal ControlApiWindow(LocalControlApiController controller)
    {
        Title = "Aurora · 本机 API"; Width = 500; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(34,35,38));
        SourceInitialized += (_,_) => NativeWindowTheme.Apply(this);
        Foreground = Brushes.White; FontFamily = new("Segoe UI Variable, Microsoft YaHei UI"); FontSize = 14;
        var panel = new StackPanel { Margin = new(24) }; Content = panel;
        var enabled = new CheckBox { Content = "启用本机 API", Foreground = Brushes.White, Margin = new(0,0,0,16) };
        var status = new TextBlock { Margin = new(0,0,0,14) };
        var endpoint = new TextBox { IsReadOnly = true, Margin = new(0,4,0,14) };
        var connection = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new(0,4,0,16) };
        panel.Children.Add(enabled); panel.Children.Add(status); panel.Children.Add(new TextBlock { Text="接口地址" }); panel.Children.Add(endpoint);
        panel.Children.Add(new TextBlock { Text="连接文件" }); panel.Children.Add(connection);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var copy = new Button { Content="复制令牌", Padding=new(14,8,14,8), Margin=new(0,0,8,0) };
        var rotate = new Button { Content="更换令牌", Padding=new(14,8,14,8), ToolTip="当前 API 连接和任务将停止" };
        buttons.Children.Add(copy); buttons.Children.Add(rotate); panel.Children.Add(buttons);
        void Refresh()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(Refresh); return; }
            _refreshing=true; enabled.IsChecked=controller.Enabled; status.Text=controller.Status;
            endpoint.Text=controller.Endpoint; connection.Text=controller.ConnectionPath;
            enabled.IsEnabled=!_changing; copy.IsEnabled=rotate.IsEnabled=controller.Enabled&&!_changing; _refreshing=false;
        }
        async Task Apply(Func<Task> change)
        {
            _changing=true;Refresh();
            try { await change(); } catch { status.Text="操作未完成"; }
            finally { _changing=false; Refresh(); }
        }
        enabled.Checked += async (_,_) => { if (!_refreshing) await Apply(() => controller.SetEnabledAsync(true)); };
        enabled.Unchecked += async (_,_) => { if (!_refreshing) await Apply(() => controller.SetEnabledAsync(false)); };
        copy.Click += (_,_) => { if (controller.Token is { } token) Clipboard.SetText(token); };
        rotate.Click += async (_,_) => await Apply(controller.RotateAsync);
        controller.Changed+=Refresh; Closed+=(_,_)=>controller.Changed-=Refresh; Refresh();
    }
}
