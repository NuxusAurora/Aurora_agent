using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ClearDesk.Desktop;

// Only Aurora-owned browser surfaces. No external browser profile or host-object bridge.
internal sealed class BrowserTools(string dataRoot, string workspace, Dispatcher dispatcher) : IBrowserToolAdapter, IDisposable
{
    private sealed record SavedTab(string Id, string Url);
    private readonly ConversationFile<SavedTab[]> _savedFile = new(Path.Combine(dataRoot, "browser-tabs.json"), "浏览器标签", 65536,
        tabs => tabs.Length <= 24 && tabs.All(tab => tab is not null && tab.Id is { Length: 32 } && tab.Url is { Length: <= 2048 } && Uri.TryCreate(tab.Url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0));
    private SavedTab[]? _saved;
    private sealed class Tab(string id, Window window, WebView2 view, TextBlock address, TextBlock status)
    {
        public string Id = id;
        public Window Window = window;
        public WebView2 View = view;
        public TextBlock Address = address;
        public TextBlock Status = status;
        public int Generation;
        public int Context;
        public int ContextGeneration = -1;
        public string Popup = "";
        public bool Closed;
        public string FrameId = "";
        public TaskCompletionSource<CoreWebView2DownloadOperation>? Download;
        public string DownloadPath = "";
        public string ObserverEpoch = Guid.NewGuid().ToString("N");
    }
    private readonly Dictionary<string, Tab> _tabs = [];
    private CoreWebView2Environment? _environment;
    private bool _disposed;
    internal Window[] Windows => _tabs.Values.Select(tab => tab.Window).ToArray();
    public Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation) =>
        dispatcher.InvokeAsync(() => ExecuteUiAsync(tool, arguments, cancellation)).Task.Unwrap();
    public Task<string> DescribeAsync(string tool, JsonElement arguments, CancellationToken cancellation) =>
        dispatcher.InvokeAsync(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            if (!arguments.TryGetProperty("tab", out var value)) return "Aurora独立浏览器；可见页面及登录会话属于此应用。\n";
            if (tool == "browser_restore") return "恢复的网页：" + Saved().FirstOrDefault(tab => tab.Id == value.GetString())?.Url + "\n重新加载不重放操作。\n";
            var tab = Get(value.GetString()!);
            var description = "目标网页：" + tab.View.Source?.AbsoluteUri + "\n";
            if (arguments.TryGetProperty("element", out _)) description += (await EvaluateAsync(tab, BrowserScripts.Describe, arguments, cancellation)).GetRawText() + "\n";
            return description;
        }).Task.Unwrap();
    public void Reset() => OnUi(() => { foreach (var tab in _tabs.Values) { tab.Context = 0; tab.ContextGeneration = -1; tab.Generation++; tab.ObserverEpoch = Guid.NewGuid().ToString("N"); tab.FrameId = ""; } });
    private async Task<string> ExecuteUiAsync(string tool, JsonElement args, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_disposed) throw new InvalidOperationException("Aurora浏览器已关闭。");
        if (tool == "browser_tabs") return JsonSerializer.Serialize(new { tabs = _tabs.Values.Select(tab => new { tab = tab.Id, url = tab.View.Source?.AbsoluteUri, title = tab.Window.Title }),
            restorable = Saved().Where(tab => !_tabs.ContainsKey(tab.Id)).Select(tab => new { tab = tab.Id, url = tab.Url }) });
        if (tool == "browser_restore")
        {
            var savedId = args.GetProperty("tab").GetString()!;
            if (_tabs.TryGetValue(savedId, out var existing)) return await InspectAsync(existing, cancellation);
            var saved = Saved().SingleOrDefault(tab => tab.Id == savedId) ?? throw new InvalidOperationException("没有这个已保存的Aurora标签。");
            var restored = await CreateAsync(cancellation, saved.Id);
            try { await NavigateAsync(restored, saved.Url, cancellation); return await InspectAsync(restored, cancellation); }
            catch { Close(restored); throw; }
        }
        if (tool == "browser_open")
        {
            var tab = await CreateAsync(cancellation);
            try { await NavigateAsync(tab, Url(args.GetProperty("url").GetString()!).AbsoluteUri, cancellation); return await InspectAsync(tab, cancellation); }
            catch { Close(tab); throw; }
        }
        var target = Get(args.GetProperty("tab").GetString()!);
        if (tool == "browser_close") { Close(target); return JsonSerializer.Serialize(new { tab = target.Id, closed = true }); }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(tool == "browser_wait" ? 18 : 25));
        var token = timeout.Token;
        try
        {
            switch (tool)
            {
                case "browser_navigate": await NavigateAsync(target, Url(args.GetProperty("url").GetString()!).AbsoluteUri, token); break;
                case "browser_inspect": return await InspectAsync(target, token);
                case "browser_frame":
                    var frameId = args.GetProperty("frame_id").GetString()!;
                    if (frameId.Length != 0 && !(await FramesAsync(target, token)).Any(frame => frame.Id == frameId)) throw new InvalidOperationException("没有这个已观测页面框架。");
                    target.FrameId = frameId; target.Context = 0; target.ContextGeneration = -1; break;
                case "browser_click": await EvaluateAsync(target, BrowserScripts.Click, args, token); break;
                case "browser_type": await EvaluateAsync(target, BrowserScripts.Type, args, token); break;
                case "browser_select": await EvaluateAsync(target, BrowserScripts.Select, args, token); break;
                case "browser_upload": await UploadAsync(target, args, token); break;
                case "browser_download": return await DownloadAsync(target, args, token);
                case "browser_scroll": await EvaluateAsync(target, "(() => {scrollBy(0,args.delta);return {x:scrollX,y:scrollY};})()", args, token); break;
                case "browser_key": await KeyAsync(target, args.GetProperty("key").GetString()!, token); break;
                case "browser_history":
                    var direction = args.GetProperty("direction").GetString();
                    if (direction == "back") { if (!target.View.CoreWebView2.CanGoBack) throw new InvalidOperationException("没有上一页。"); target.View.CoreWebView2.GoBack(); }
                    else if (direction == "forward") { if (!target.View.CoreWebView2.CanGoForward) throw new InvalidOperationException("没有下一页。"); target.View.CoreWebView2.GoForward(); }
                    else target.View.CoreWebView2.Reload();
                    await Task.Delay(150, token); break;
                case "browser_wait":
                    var expected = args.GetProperty("text").GetString()!;
                    if (expected.Length == 0) throw new ArgumentException("等待条件不能为空。");
                    var end = DateTimeOffset.UtcNow.AddSeconds(args.TryGetProperty("timeout_seconds", out var seconds) ? seconds.GetInt32() : 10);
                    while (true)
                    {
                        var text = await EvaluateAsync(target, "document.body?.innerText||''", default, token);
                        if (text.GetString()!.Contains(expected, StringComparison.Ordinal)) break;
                        if (DateTimeOffset.UtcNow >= end) throw new TimeoutException("网页等待超时，未观察到要求的内容。");
                        await Task.Delay(200, token);
                    }
                    break;
                case "browser_capture": return await CaptureAsync(target, token);
                case "browser_verify":
                    var proof = await EvaluateAsync(target, BrowserScripts.Verify, args, token);
                    if (!proof.GetProperty("matched").GetBoolean()) throw new InvalidOperationException("网页结果读回与预期不一致；没有报告成功。");
                    return JsonSerializer.Serialize(new { tab = target.Id, verification_target = "browser:" + target.Id, verified = true, proof });
                default: throw new InvalidOperationException("浏览器不接受这个工具。");
            }
            await Task.Delay(120, token);
            return await InspectAsync(target, token, NativeToolCatalog.ChangesInteraction(tool));
        }
        catch (OperationCanceledException)
        {
            // Closing stops a queued renderer action from arriving after cancellation.
            Close(target);
            if (cancellation.IsCancellationRequested) throw;
            throw new TimeoutException("网页操作超时，目标标签已关闭；已发起的网站操作可能保留。");
        }
    }
    private static Uri Url(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https") || url.UserInfo.Length != 0)
            throw new ArgumentException("Aurora浏览器只接受不含凭据的HTTP/HTTPS地址。");
        return url;
    }
    private async Task<Tab> CreateAsync(CancellationToken cancellation, string? restoredId = null)
    {
        if (_tabs.Count >= 8) throw new InvalidOperationException("最多同时打开8个Aurora标签，请先关闭不用的页面。");
        var address = new TextBlock { Foreground = Brushes.WhiteSmoke, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(16, 10, 16, 4) };
        var status = new TextBlock { Foreground = Brushes.LightGray, FontSize = 11, Text = "正在加载…", Margin = new Thickness(16, 0, 16, 10) };
        var view = new WebView2();
        var grid = new Grid(); grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new());
        grid.Children.Add(address); Grid.SetRow(status, 1); grid.Children.Add(status); Grid.SetRow(view, 2); grid.Children.Add(view);
        var area = SystemParameters.WorkArea;
        var window = new Window { Title = "Aurora 浏览器", Width = Math.Min(960, area.Width * .9), Height = Math.Min(680, area.Height * .9), MinWidth = 400, MinHeight = 300,
            Background = new SolidColorBrush(Color.FromRgb(37, 39, 43)), FontFamily = new("Segoe UI"), Content = grid, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var tab = new Tab(restoredId ?? Guid.NewGuid().ToString("N"), window, view, address, status); _tabs.Add(tab.Id, tab);
        window.Closed += (_, _) => Close(tab); window.Show();
        try
        {
            _environment ??= await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(dataRoot, "browser-profile")).WaitAsync(cancellation);
            await view.EnsureCoreWebView2Async(_environment).WaitAsync(cancellation);
            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false; core.Settings.IsPasswordAutosaveEnabled = false; core.Settings.IsGeneralAutofillEnabled = false;
            view.AllowExternalDrop = false;
            core.NavigationStarting += (_, e) =>
            {
                try { Url(e.Uri); tab.Generation++; tab.Context = 0; tab.ContextGeneration = -1; tab.FrameId = ""; status.Text = "正在加载…"; }
                catch (ArgumentException) { e.Cancel = true; status.Text = "已阻止非网页导航。"; }
            };
            core.NavigationCompleted += (_, e) => { status.Text = e.IsSuccess ? "页面已加载" : "页面加载失败：" + e.WebErrorStatus; address.Text = view.Source?.AbsoluteUri ?? ""; window.Title = "Aurora 浏览器 · " + core.DocumentTitle; };
            core.NewWindowRequested += (_, e) => { e.Handled = true; tab.Popup = e.Uri[..Math.Min(e.Uri.Length, 2048)]; status.Text = "新标签已阻止"; };
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) =>
            {
                var permitted = tab.Download;
                if (permitted is null || permitted.Task.IsCompleted || e.DownloadOperation.TotalBytesToReceive > 20 * 1024 * 1024)
                { e.Cancel = true; status.Text = "下载已阻止"; return; }
                e.Handled = true; e.ResultFilePath = tab.DownloadPath; permitted.TrySetResult(e.DownloadOperation);
            };
            core.ProcessFailed += (_, _) => { status.Text = "浏览器进程异常"; tab.Generation++; tab.Context = 0; };
            return tab;
        }
        catch { Close(tab); throw; }
    }
    private static async Task NavigateAsync(Tab tab, string url, CancellationToken cancellation)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        { if (e.IsSuccess) completion.TrySetResult(); else completion.TrySetException(new IOException("网页加载失败：" + e.WebErrorStatus)); }
        tab.View.CoreWebView2.NavigationCompleted += Completed;
        try { tab.View.CoreWebView2.Navigate(url); await completion.Task.WaitAsync(TimeSpan.FromSeconds(25), cancellation); }
        finally { tab.View.CoreWebView2.NavigationCompleted -= Completed; }
    }
    private async Task<JsonElement> EvaluateAsync(Tab tab, string program, JsonElement args, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (tab.Context == 0 || tab.ContextGeneration != tab.Generation)
        {
            var tree = await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}").WaitAsync(cancellation);
            using var frame = JsonDocument.Parse(tree);
            var world = await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.createIsolatedWorld", JsonSerializer.Serialize(new { frameId = tab.FrameId.Length == 0 ? frame.RootElement.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString() : tab.FrameId, worldName = "AuroraObservedPage" })).WaitAsync(cancellation);
            using var context = JsonDocument.Parse(world); tab.Context = context.RootElement.GetProperty("executionContextId").GetInt32(); tab.ContextGeneration = tab.Generation;
        }
        var expression = "(() => { const observerEpoch=" + JsonSerializer.Serialize(tab.ObserverEpoch) + ";const args=" + (args.ValueKind == JsonValueKind.Undefined ? "{}" : args.GetRawText()) + "; return " + program + ";})()";
        var result = await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression, contextId = tab.Context, returnByValue = true, awaitPromise = false })).WaitAsync(cancellation);
        using var document = JsonDocument.Parse(result);
        if (document.RootElement.TryGetProperty("exceptionDetails", out var error))
            throw new InvalidOperationException("网页操作未完成：" + (error.TryGetProperty("exception", out var exception) && exception.TryGetProperty("description", out var description) ? description.GetString()![..Math.Min(description.GetString()!.Length, 300)] : "目标已改变，请重新读取。"));
        if (!document.RootElement.GetProperty("result").TryGetProperty("value", out var value)) throw new InvalidOperationException("网页未返回有界结果。");
        cancellation.ThrowIfCancellationRequested(); return value.Clone();
    }
    private async Task<string> InspectAsync(Tab tab, CancellationToken cancellation, bool changed = false)
    {
        var page = await EvaluateAsync(tab, BrowserScripts.Inspect, default, cancellation);
        Remember(tab.Id, tab.View.Source!.AbsoluteUri);
        var json = JsonSerializer.Serialize(new { tab = tab.Id, verification_target = "browser:" + tab.Id, action_requested = changed, page, selected_frame = tab.FrameId,
            frames = await FramesAsync(tab, cancellation), blocked_popup = tab.Popup });
        if (json.Length > 16384) throw new InvalidDataException("页面观测超出结果上限。");
        return json;
    }
    private sealed record ObservedFrame(string Id, string Url, string Name);
    private static async Task<ObservedFrame[]> FramesAsync(Tab tab, CancellationToken cancellation)
    {
        using var tree = JsonDocument.Parse(await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}").WaitAsync(cancellation));
        var result = new List<ObservedFrame>();
        void Walk(JsonElement node)
        {
            if (result.Count >= 24) return;
            var frame = node.GetProperty("frame"); var url = frame.GetProperty("url").GetString()!; var name = frame.TryGetProperty("name", out var value) ? value.GetString()! : "";
            result.Add(new(frame.GetProperty("id").GetString()!, url[..Math.Min(url.Length, 1000)], name[..Math.Min(name.Length, 100)]));
            if (node.TryGetProperty("childFrames", out var children)) foreach (var child in children.EnumerateArray()) Walk(child);
        }
        Walk(tree.RootElement.GetProperty("frameTree")); return [.. result];
    }
    private async Task UploadAsync(Tab tab, JsonElement args, CancellationToken cancellation)
    {
        // Initialize the isolated world, then return the observed DOM node as an object handle.
        await EvaluateAsync(tab, BrowserScripts.Describe, args, cancellation);
        var expression = "(() => {const observerEpoch=" + JsonSerializer.Serialize(tab.ObserverEpoch) + ";const args=" + args.GetRawText() + ";" + BrowserScripts.Target + "if(e.tagName!=='INPUT'||e.type!=='file')throw Error('目标不是文件输入');return e;})()";
        using var evaluated = JsonDocument.Parse(await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression, contextId = tab.Context, returnByValue = false })).WaitAsync(cancellation));
        if (evaluated.RootElement.TryGetProperty("exceptionDetails", out _)) throw new InvalidOperationException("文件输入目标已失效或类型不符。");
        var objectId = evaluated.RootElement.GetProperty("result").GetProperty("objectId").GetString()!;
        try
        {
            using var described = JsonDocument.Parse(await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("DOM.describeNode", JsonSerializer.Serialize(new { objectId })).WaitAsync(cancellation));
            var backendNodeId = described.RootElement.GetProperty("node").GetProperty("backendNodeId").GetInt32();
            await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("DOM.setFileInputFiles", JsonSerializer.Serialize(new { files = new[] { args.GetProperty("path").GetString() }, backendNodeId })).WaitAsync(cancellation);
            var actual = await EvaluateAsync(tab, "(() => {" + BrowserScripts.Target + "return [...e.files].map(f=>({name:f.name,size:f.size}));})()", args, cancellation);
            var info = new FileInfo(args.GetProperty("path").GetString()!);
            if (actual.GetArrayLength() != 1 || actual[0].GetProperty("name").GetString() != info.Name || actual[0].GetProperty("size").GetInt64() != info.Length)
                throw new IOException("网页上传文件读回不一致。");
        }
        finally { await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.releaseObject", JsonSerializer.Serialize(new { objectId })); }
    }
    private async Task<string> DownloadAsync(Tab tab, JsonElement args, CancellationToken cancellation)
    {
        Directory.CreateDirectory(workspace); var path = Path.Combine(workspace, "browser-download-" + Guid.NewGuid().ToString("N") + ".bin");
        NativeToolRuntime.ValidateArtifactPath(workspace, path);
        tab.DownloadPath = path; tab.Download = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CoreWebView2DownloadOperation? operation = null; var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Progress(object? sender, object e) { if (operation!.BytesReceived > 20 * 1024 * 1024) { operation.Cancel(); completed.TrySetException(new IOException("下载超过20MiB限制。")); } }
        void State(object? sender, object e)
        {
            if (operation!.State == CoreWebView2DownloadState.Completed) completed.TrySetResult();
            else if (operation.State == CoreWebView2DownloadState.Interrupted) completed.TrySetException(new IOException("下载中断：" + operation.InterruptReason));
        }
        try
        {
            await EvaluateAsync(tab, BrowserScripts.Click, args, cancellation);
            operation = await tab.Download.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellation);
            operation.BytesReceivedChanged += Progress; operation.StateChanged += State;
            Progress(null, EventArgs.Empty); State(null, EventArgs.Empty);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (new FileInfo(path).Length > 20 * 1024 * 1024) throw new IOException("下载超过20MiB限制。");
            var bytes = await File.ReadAllBytesAsync(path, cancellation);
            if (bytes.Length > 20 * 1024 * 1024) throw new IOException("下载超过20MiB限制。");
            return JsonSerializer.Serialize(new { tab = tab.Id, path, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                verification_target = "browser:" + tab.Id, download_verified = true, executable_started = false });
        }
        catch { operation?.Cancel(); if (File.Exists(path)) { try { File.Delete(path); } catch (IOException) { } } throw; }
        finally { tab.Download = null; tab.DownloadPath = ""; if (operation is not null) { operation.BytesReceivedChanged -= Progress; operation.StateChanged -= State; } }
    }
    private SavedTab[] Saved()
    {
        _saved ??= _savedFile.Load([]);
        if (_savedFile.Warning.Contains("无法恢复", StringComparison.Ordinal)) throw new IOException(_savedFile.Warning + "未覆盖浏览器标签记录。");
        return _saved;
    }
    private void Remember(string id, string url)
    {
        Url(url);
        // Authorization query values are not needed to reopen the page after a restart.
        var uri = new Uri(url);
        if (uri.Query.Split('&').Any(part => new[] { "token", "password", "secret", "code", "access_token", "key" }.Contains(part.TrimStart('?').Split('=')[0], StringComparer.OrdinalIgnoreCase)))
            url = uri.GetLeftPart(UriPartial.Path);
        var saved = Saved();
        if (saved.Any(tab => tab.Id == id && tab.Url == url)) return;
        var next = saved.Where(tab => tab.Id != id).Append(new SavedTab(id, url)).TakeLast(24).ToArray();
        if (!_savedFile.TrySave(next)) throw new IOException("浏览器标签未能保存，进度停止。" + _savedFile.Warning);
        _saved = next;
    }
    private async Task<string> CaptureAsync(Tab tab, CancellationToken cancellation)
    {
        Directory.CreateDirectory(workspace);
        var path = Path.Combine(workspace, "browser-" + Guid.NewGuid().ToString("N") + ".png"); NativeToolRuntime.ValidateArtifactPath(workspace, path);
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await tab.View.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file).WaitAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return JsonSerializer.Serialize(new { tab = tab.Id, path, verification_target = "browser:" + tab.Id, model_can_see_image = false });
        }
        catch { if (File.Exists(path)) File.Delete(path); throw; }
    }
    private async Task KeyAsync(Tab tab, string key, CancellationToken cancellation)
    {
        var password = await EvaluateAsync(tab, "document.activeElement?.type==='password'", default, cancellation);
        if (password.GetBoolean() && key is not ("Tab" or "Escape")) throw new InvalidOperationException("密码输入必须由用户手动完成。");
        tab.Window.Activate(); tab.View.Focus();
        var codes = new Dictionary<string, int> { ["Enter"] = 13, ["Tab"] = 9, ["Escape"] = 27, ["ArrowDown"] = 40, ["ArrowUp"] = 38, ["Home"] = 36, ["End"] = 35, ["PageDown"] = 34, ["PageUp"] = 33, ["Backspace"] = 8, ["Control+A"] = 65 };
        if (!codes.TryGetValue(key, out var code)) throw new ArgumentException("不支持这个按键。");
        var modifiers = key == "Control+A" ? 2 : 0; var name = key == "Control+A" ? "a" : key;
        await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(new { type = "keyDown", key = name, windowsVirtualKeyCode = code, modifiers })).WaitAsync(cancellation);
        await tab.View.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(new { type = "keyUp", key = name, windowsVirtualKeyCode = code, modifiers })).WaitAsync(cancellation);
    }
    private Tab Get(string id) => _tabs.TryGetValue(id, out var tab) && !tab.Closed ? tab : throw new InvalidOperationException("Aurora标签已关闭或不存在。");
    private void Close(Tab tab)
    {
        if (tab.Closed) return; tab.Closed = true; _tabs.Remove(tab.Id); tab.Context = 0; tab.View.Dispose(); tab.Window.Close();
    }
    private void OnUi(Action action) { if (dispatcher.CheckAccess()) action(); else dispatcher.Invoke(action); }
    public void Dispose() => OnUi(() => { if (_disposed) return; _disposed = true; foreach (var tab in _tabs.Values.ToArray()) Close(tab); });
}
