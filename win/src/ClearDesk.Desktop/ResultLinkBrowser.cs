using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ClearDesk.Desktop;

// A user-operated browser, deliberately separate from model-controlled BrowserTools.
internal sealed class ResultLinkBrowser : Window
{
    private static ResultLinkBrowser? _recent;
    private readonly TabControl _tabs = new() { Background = Brushes.Transparent, BorderThickness = new(0) };
    private readonly Dictionary<TabItem, WebView2> _views = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task<CoreWebView2Environment> _environment;
    private readonly string _profile;
    internal int TabCount => _views.Count;
    internal bool IsClosed { get; private set; }
    internal WebView2[] Views => [.. _views.Values];

    internal ResultLinkBrowser(string? profile = null)
    {
        Title = "Aurora · 浏览器"; Width = 1000; Height = 720; MinWidth = 420; MinHeight = 300;
        Background = new SolidColorBrush(Color.FromRgb(29, 32, 38)); Foreground = Brushes.White;
        Content = _tabs;
        _profile = profile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClearDesk", "result-browser-profile");
        _environment = CoreWebView2Environment.CreateAsync(userDataFolder: _profile);
        Activated += (_, _) => _recent = this;
        Closed += (_, _) =>
        {
            IsClosed = true; _lifetime.Cancel();
            foreach (var view in _views.Values) view.Dispose();
            _views.Clear(); _tabs.Items.Clear();
            if (ReferenceEquals(_recent, this)) _recent = null;
        };
    }

    internal static async Task OpenAsync(string address, bool newWindow)
    {
        var browser = !newWindow && _recent is { IsClosed: false } existing ? existing : new ResultLinkBrowser(_recent?._profile);
        if (!browser.IsVisible) browser.Show();
        if (browser.WindowState == WindowState.Minimized) browser.WindowState = WindowState.Normal;
        browser.Activate();
        try { await browser.AddTabAsync(address); }
        catch { if (!browser.IsClosed && browser.TabCount == 0) browser.Close(); throw; }
    }

    internal async Task AddTabAsync(string address)
    {
        if (ResultLink.Parse(address) is not { IsFile: false } target) throw new InvalidOperationException("仅支持HTTP或HTTPS网页。");
        if (IsClosed) throw new OperationCanceledException();
        var view = new WebView2(); var tab = new TabItem();
        var label = new TextBlock { Text = new Uri(address).Host, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var close = new Button { Content = "×", Width = 26, Height = 26, Margin = new(10, 0, 0, 0), ToolTip = "关闭标签页" };
        var header = new StackPanel { Orientation = Orientation.Horizontal }; header.Children.Add(label); header.Children.Add(close); tab.Header = header;
        var addressBar = new TextBox { Text = target.Address, IsReadOnly = true, Padding = new(10, 8, 10, 8), BorderThickness = new(0),
            Background = Background, Foreground = Foreground };
        System.Windows.Automation.AutomationProperties.SetName(addressBar, "网页地址");
        var panel = new DockPanel(); DockPanel.SetDock(addressBar, Dock.Top); panel.Children.Add(addressBar); panel.Children.Add(view); tab.Content = panel;
        _views.Add(tab, view); _tabs.Items.Add(tab); _tabs.SelectedItem = tab;
        void Remove()
        {
            if (!_views.Remove(tab)) return;
            _tabs.Items.Remove(tab); view.Dispose();
            if (_views.Count == 0 && !IsClosed) Close();
        }
        close.Click += (_, _) => Remove();
        try
        {
            var environment = await _environment.WaitAsync(_lifetime.Token);
            if (!_views.ContainsKey(tab)) return;
            await view.EnsureCoreWebView2Async(environment).WaitAsync(_lifetime.Token);
            if (IsClosed || !_views.ContainsKey(tab)) return;
            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.PermissionRequested += (_, args) => { args.State = CoreWebView2PermissionState.Deny; args.Handled = true; };
            core.NavigationStarting += (_, args) =>
            {
                if (ResultLink.Parse(args.Uri) is not { IsFile: false }) args.Cancel = true;
            };
            core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
            core.SourceChanged += (_, _) => { if (!IsClosed && _views.ContainsKey(tab)) addressBar.Text = core.Source; };
            core.DocumentTitleChanged += (_, _) => { if (!IsClosed && _views.ContainsKey(tab)) label.Text = core.DocumentTitle; };
            core.NewWindowRequested += async (_, args) =>
            {
                args.Handled = true;
                if (!args.IsUserInitiated || IsClosed || ResultLink.Parse(args.Uri) is not { IsFile: false }) return;
                try { await AddTabAsync(args.Uri); }
                catch (Exception error) { if (!IsClosed) MessageBox.Show(this, "无法打开网页：" + error.Message, "Aurora"); }
            };
            core.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess && !IsClosed && _views.ContainsKey(tab)) addressBar.Text = "加载失败 · " + target.Address;
            };
            core.Navigate(target.Address);
        }
        catch when (IsClosed || !_views.ContainsKey(tab)) { }
        catch { if (!IsClosed) Remove(); throw; }
    }
}
