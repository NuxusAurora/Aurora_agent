using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClearDesk.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ClearDesk.Desktop;

// Only renders the widget's authored document. No native object, tool bridge, or account data.
internal sealed class CustomWidgetView : Grid, IDisposable
{
    private readonly WebView2 _web = new();
    private readonly TextBlock _status = new() { Text = "正在加载组件…", TextWrapping = TextWrapping.Wrap, Margin = new(20), VerticalAlignment = VerticalAlignment.Center };
    private readonly string _origin;
    private readonly string _profile;
    private Widget _model;
    private bool _closed;
    private bool _initialized;
    internal Task Ready { get; private set; } = Task.CompletedTask;
    internal WebView2 Browser => _web;
    internal string Failure { get; private set; } = "";
    internal CustomWidgetView(Widget model, string dataRoot)
    {
        _model = model;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(model.Id + ":" + model.Document!.Title)))[..24].ToLowerInvariant();
        _origin = "https://widget-" + key + ".aurora.invalid/";
        _profile = Path.Combine(dataRoot, "widget-web", key);
        Children.Add(_web); Children.Add(_status);
        Loaded += OnLoaded;
    }
    private void OnLoaded(object sender, RoutedEventArgs args) { Loaded -= OnLoaded; Ready = InitializeAsync(); }
    private async Task InitializeAsync()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: _profile);
            if (_closed) return;
            await _web.EnsureCoreWebView2Async(environment);
            if (_closed) return;
            var core = _web.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false; core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false; core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false; core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false; core.Settings.IsPasswordAutosaveEnabled = false;
            _web.AllowExternalDrop = false;
            core.NavigationStarting += OnNavigation;
            core.FrameNavigationStarting += OnFrameNavigation;
            core.NewWindowRequested += OnNewWindow;
            core.PermissionRequested += OnPermission;
            core.DownloadStarting += OnDownload;
            core.WebResourceRequested += OnResource;
            core.NavigationCompleted += OnCompleted;
            core.ProcessFailed += OnProcessFailed;
            _initialized = true;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                for(const k of ['RTCPeerConnection','webkitRTCPeerConnection','WebSocket','Worker','SharedWorker','showOpenFilePicker','showSaveFilePicker','showDirectoryPicker']){
                  try{Object.defineProperty(globalThis,k,{value:undefined,writable:false,configurable:false});}catch{}
                }
                for(const k of ['click','showPicker']){
                  const original=HTMLInputElement.prototype[k];
                  if(original)Object.defineProperty(HTMLInputElement.prototype,k,{value:function(...a){if(this.type==='file')return;return original.apply(this,a);},writable:false,configurable:false});
                }
                document.addEventListener('click',e=>{if(e.target instanceof HTMLInputElement&&e.target.type==='file')e.preventDefault();},true);
                const disableFiles=()=>document.querySelectorAll('input[type=file]').forEach(e=>{if(!e.disabled)e.disabled=true;});
                new MutationObserver(disableFiles).observe(document,{childList:true,subtree:true,attributes:true,attributeFilter:['type','disabled']});
                """);
            if (_closed) return;
            core.Navigate(_origin);
        }
        catch (Exception error) when (error is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException or IOException)
        {
            if (!_closed) { Failure = error is WebView2RuntimeNotFoundException ? "需要安装Microsoft Edge WebView2 Runtime才能显示自编组件。" : "自编组件加载失败，请重试或修改组件。"; _status.Text = Failure; _web.Visibility = Visibility.Collapsed; }
        }
    }
    internal void Update(Widget model)
    {
        var documentChanged = _model.Document != model.Document || _model.Color != model.Color || _model.Appearance != model.Appearance || _model.FontSize != model.FontSize;
        _model = model;
        if (_initialized && !_closed && documentChanged) { _status.Visibility = Visibility.Visible; _status.Text = "正在加载组件…"; _web.CoreWebView2.Reload(); }
    }
    private void OnNavigation(object? sender, CoreWebView2NavigationStartingEventArgs args)
    { if (args.Uri.Split('#')[0] != _origin) args.Cancel = true; }
    private void OnFrameNavigation(object? sender, CoreWebView2NavigationStartingEventArgs args) => args.Cancel = true;
    private void OnNewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs args) => args.Handled = true;
    private void OnPermission(object? sender, CoreWebView2PermissionRequestedEventArgs args) { args.State = CoreWebView2PermissionState.Deny; args.Handled = true; }
    private void OnDownload(object? sender, CoreWebView2DownloadStartingEventArgs args) { args.Cancel = true; args.Handled = true; }
    private void OnResource(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        var ownDocument = !_closed && args.Request.Uri == _origin && args.ResourceContext == CoreWebView2WebResourceContext.Document;
        const string policy = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; font-src data:; connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; worker-src 'none'";
        var html = ownDocument ? "<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>" +
            "<style>:root{font-family:'Segoe UI',sans-serif;color:" + _model.Color + ";background:" + (_model.Appearance == "dark" ? "#25282d" : "#f8fafb") + ";color-scheme:" + _model.Appearance + "}*{box-sizing:border-box}body{margin:0}button,input,select,textarea{font:inherit;color:#24323f;background:#fff}:focus-visible{outline:2px solid #427aab;outline-offset:2px}@media(prefers-reduced-motion:reduce){*,*::before,*::after{animation:none!important;transition:none!important}}</style></head><body>" + _model.Document!.Html + "</body></html>" : "";
        args.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), ownDocument ? 200 : 403,
            ownDocument ? "OK" : "Blocked", "Content-Type: text/html; charset=utf-8\r\nContent-Security-Policy: " + policy + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
    }
    private void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (_closed) return;
        Failure = args.IsSuccess ? "" : "组件页面未能加载。";
        _status.Text = Failure; _status.Visibility = args.IsSuccess ? Visibility.Collapsed : Visibility.Visible;
    }
    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    { if (!_closed) { Failure = "组件运行已停止，请让Aurora更新或重建组件。"; _status.Text = Failure; _status.Visibility = Visibility.Visible; } }
    public void Dispose()
    {
        if (_closed) return; _closed = true; Loaded -= OnLoaded;
        if (_initialized)
        {
            var core = _web.CoreWebView2;
            core.NavigationStarting -= OnNavigation; core.FrameNavigationStarting -= OnFrameNavigation;
            core.NewWindowRequested -= OnNewWindow; core.PermissionRequested -= OnPermission;
            core.DownloadStarting -= OnDownload;
            core.WebResourceRequested -= OnResource; core.NavigationCompleted -= OnCompleted; core.ProcessFailed -= OnProcessFailed;
        }
        _web.Dispose(); Children.Clear();
    }
}
