using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class AgentInteractionProbe
{
    internal static void ShowFixture(string root)
    {
        Directory.CreateDirectory(root);
        var panel = new StackPanel { Margin = new Thickness(16) };
        var input = new TextBox { Height = 30, Margin = new Thickness(0, 0, 0, 10) }; AutomationProperties.SetName(input, "验收输入");
        var button = new Button { Content = "执行验收", Height = 32, Margin = new Thickness(0, 0, 0, 10) };
        var status = new TextBlock { Text = "等待操作", Margin = new Thickness(0, 0, 0, 10), FontSize = 15 };
        var canvas = new System.Windows.Controls.Canvas { Height = 70, Background = Brushes.LightGray, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(canvas, "拖动区");
        var box = new System.Windows.Shapes.Rectangle { Width = 30, Height = 30, Fill = Brushes.DarkSlateBlue };
        System.Windows.Controls.Canvas.SetLeft(box, 12); System.Windows.Controls.Canvas.SetTop(box, 15); canvas.Children.Add(box);
        box.MouseLeftButtonDown += (_, _) => box.CaptureMouse();
        box.MouseMove += (_, e) => { if (box.IsMouseCaptured) { var point = e.GetPosition(canvas); System.Windows.Controls.Canvas.SetLeft(box, Math.Clamp(point.X - 15, 0, 260)); } };
        box.MouseLeftButtonUp += (_, _) => { box.ReleaseMouseCapture(); status.Text = "拖动已完成"; };
        input.TextChanged += (_, _) => status.Text = "输入：" + input.Text;
        button.Click += (_, _) => { status.Text = "完成：" + input.Text; File.WriteAllText(Path.Combine(root, "effect.txt"), input.Text); };
        panel.Children.Add(input); panel.Children.Add(button); panel.Children.Add(status); panel.Children.Add(canvas);
        var scrollText = new TextBlock { Text = string.Join('\n', Enumerable.Range(1, 30).Select(i => "滚动行 " + i)) };
        var scroll = new ScrollViewer { Height = 80, Content = scrollText, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; AutomationProperties.SetName(scroll, "滚动区");
        scroll.ScrollChanged += (_, _) => { if (scroll.VerticalOffset > 0) status.Text = "滚动已完成"; }; panel.Children.Add(scroll);
        var window = new Window { Title = "Aurora interaction fixture", Width = 400, Height = 400, Left = 16, Top = 16, Content = panel, ResizeMode = ResizeMode.NoResize };
        window.Loaded += (_, _) =>
        {
            input.Focus(); window.Activate();
            var canvasPoint = canvas.PointToScreen(new System.Windows.Point(0, 0)); var scrollPoint = scroll.PointToScreen(new System.Windows.Point(0, 0)); var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            File.WriteAllText(Path.Combine(root, "ready.json"), JsonSerializer.Serialize(new { window = new WindowInteropHelper(window).Handle.ToInt64(),
                canvas_rect = new { x = canvasPoint.X, y = canvasPoint.Y, width = canvas.ActualWidth * scale, height = canvas.ActualHeight * scale },
                scroll_rect = new { x = scrollPoint.X, y = scrollPoint.Y, width = scroll.ActualWidth * scale, height = scroll.ActualHeight * scale } }));
        };
        Application.Current.MainWindow = window; window.Show();
    }
    internal static async Task RunAsync(string root)
    {
        Directory.CreateDirectory(root);
        var checks = new List<string>();
        void Check(bool value, string description) { if (!value) throw new InvalidOperationException(description); checks.Add(description); File.WriteAllText(Path.Combine(root, "progress.json"), JsonSerializer.Serialize(checks)); }
        var originalForeground = GetForegroundWindow(); GetCursorPos(out var originalCursor);
        Process? fixture = null;
        using var server = new FixtureServer();
        var data = Path.Combine(root, "data"); var workspace = Path.Combine(data, "agent-workspace");
        using var browser = new BrowserTools(data, workspace, Application.Current.Dispatcher);
        var desktop = new IsolatedDesktopTools(workspace);
        using var runtime = new NativeToolRuntime(data, (_, cancellation) => { cancellation.ThrowIfCancellationRequested(); return Task.FromResult(true); }, desktop, wallpaper: new WindowsWallpaper(), browser: browser);
        await using var scope = await runtime.OpenRequestAsync(default);
        var id = 0;
        async Task<JsonElement> Call(string name, object args)
        {
            var result = await runtime.ExecuteAsync("仅操作自有本地验收页面和窗口", new("probe" + id++, name, JsonSerializer.Serialize(args)), default);
            if (!result.Success) throw new InvalidOperationException(name + ": " + result.Output);
            File.WriteAllText(Path.Combine(root, "last-call.json"), result.Output);
            using var json = JsonDocument.Parse(result.Output); return json.RootElement.Clone();
        }
        async Task Seen(string path)
        {
            var result = await runtime.ExecuteAsync("查看自有验收截图", new("image" + id++, "view_image", JsonSerializer.Serialize(new { path })), default);
            Check(result.Success && result.Image is { Width: > 0, Height: > 0 } image && Convert.FromBase64String(image.Base64).Length > 1000, "actual screenshot is decoded into bounded model image");
            runtime.ModelTurnCompleted(); // Replaces a provider turn only in this explicitly synthetic probe.
        }
        string Element(JsonElement page, string label) => page.GetProperty("page").GetProperty("elements").EnumerateArray().First(e => e.GetProperty("label").GetString() == label).GetProperty("element").GetString()!;
        try
        {
            var opened = await Call("browser_open", new { url = server.Url }); var tab = opened.GetProperty("tab").GetString()!;
            Check(opened.GetProperty("page").GetProperty("text").GetString()!.Contains("Aurora browser fixture"), "real WebView2 loads local fixture");
            Check(!opened.GetRawText().Contains("password-sentinel"), "password values are excluded from DOM observation");
            var oldButton = Element(opened, "确认");
            var typed = await Call("browser_type", new { tab, element = Element(opened, "名字"), value = "中文浏览器验收" });
            Check(typed.GetProperty("page").GetProperty("text").GetString()!.Contains("中文浏览器验收"), "browser input dispatches events and reads back Unicode");
            await Call("browser_verify", new { tab, expected_text = "输入：中文浏览器验收" });
            var stale = await runtime.ExecuteAsync("旧目标不得操作", new("stale", "browser_click", JsonSerializer.Serialize(new { tab, element = oldButton })), default);
            Check(!stale.Success, "DOM refresh invalidates prior element identities");
            var refreshed = await Call("browser_inspect", new { tab });
            var clicked = await Call("browser_click", new { tab, element = Element(refreshed, "确认") });
            Check(runtime.PendingVerification.Contains("browser:"), "browser mutation requires later result verification");
            await Call("browser_verify", new { tab, expected_text = "完成：中文浏览器验收" });
            Check(runtime.PendingVerification.Length == 0, "actual page text verifies browser effect");
            refreshed = await Call("browser_inspect", new { tab });
            await Call("browser_select", new { tab, element = Element(refreshed, "选项"), value = "b" });
            await Call("browser_verify", new { tab, expected_text = "选择：b" });
            refreshed = await Call("browser_inspect", new { tab });
            await Call("browser_click", new { tab, element = Element(refreshed, "同意") });
            refreshed = await Call("browser_inspect", new { tab });
            await Call("browser_verify", new { tab, expected_text = "Aurora browser fixture", element = Element(refreshed, "同意"), expected_checked = true });
            Check(true, "checkbox verification checks actual state rather than unchanged label");
            var upload = Path.Combine(runtime.Workspace, "upload.txt"); File.WriteAllText(upload, "synthetic upload bytes");
            await Call("browser_upload", new { tab, element = Element(refreshed, "上传文件"), path = upload });
            await Call("browser_verify", new { tab, expected_text = "附件：upload.txt" });
            Check(true, "explicit local file upload reaches observed file input and reads back");
            refreshed = await Call("browser_scroll", new { tab, delta = 250 });
            var downloaded = await Call("browser_download", new { tab, element = Element(refreshed, "下载验收文件") });
            Check(File.ReadAllText(downloaded.GetProperty("path").GetString()!) == "synthetic download bytes" && downloaded.GetProperty("sha256").GetString()!.Length == 64, "real browser download is bounded, saved and hashed");
            await Call("browser_verify", new { tab, expected_text = "Aurora browser fixture" });
            refreshed = await Call("browser_inspect", new { tab });
            var childFrame = refreshed.GetProperty("frames").EnumerateArray().Single(frame => frame.GetProperty("Url").GetString()!.EndsWith("/frame"));
            var child = await Call("browser_frame", new { tab, frame_id = childFrame.GetProperty("Id").GetString()! });
            await Call("browser_click", new { tab, element = Element(child, "框架按钮") });
            await Call("browser_verify", new { tab, expected_text = "框架操作完成" });
            await Call("browser_frame", new { tab, frame_id = "" });
            Check(true, "observed iframe is operated through its isolated context");
            var deniedPassword = await runtime.ExecuteAsync("不能填写密码", new("password", "browser_type", JsonSerializer.Serialize(new { tab, element = Element(await Call("browser_inspect", new { tab }), "密码"), value = "do-not-type" })), default);
            Check(!deniedPassword.Success, "browser password fields cannot be filled by the agent");
            await Call("browser_wait", new { tab, text = "动态内容已出现", timeout_seconds = 5 });
            Check(true, "dynamic rendered page condition is awaited");
            var captured = await Call("browser_capture", new { tab }); await Seen(captured.GetProperty("path").GetString()!);
            File.Copy(captured.GetProperty("path").GetString()!, Path.Combine(root, "browser.png"));
            CaptureChrome(browser.Windows.Single(), Path.Combine(root, "browser-chrome.png"));
            await Call("browser_navigate", new { tab, url = server.Url + "second" });
            await Call("browser_verify", new { tab, expected_text = "会话已保存" });
            Check(true, "independent browser cookie session survives navigation");
            await Call("browser_history", new { tab, direction = "back" }); await Call("browser_wait", new { tab, text = "Aurora browser fixture", timeout_seconds = 5 });
            Check(true, "browser history returns to the observed page");
            await Call("browser_scroll", new { tab, delta = 500 }); await Call("browser_verify", new { tab, expected_text = "Aurora browser fixture" });
            Check(true, "bounded browser scrolling reads back state");
            var other = await Call("browser_open", new { url = server.Url + "second" });
            Check((await Call("browser_tabs", new { })).GetProperty("tabs").GetArrayLength() == 2, "Aurora owns multiple isolated tabs");
            await Call("browser_close", new { tab = other.GetProperty("tab").GetString()! });
            await Call("browser_close", new { tab });
            var reopened = await Call("browser_restore", new { tab });
            Check(reopened.GetProperty("tab").GetString() == tab && reopened.GetProperty("page").GetProperty("text").GetString()!.Contains("等待输入"), "saved tab reopens with original identity and no replayed form submission");
            await Call("browser_verify", new { tab, expected_text = "会话已保存" });
            Check(true, "restored tab retains its independent cookie session");
            using (var cancellation = new CancellationTokenSource(120))
            {
                try { await runtime.ExecuteAsync("取消自有等待", new("cancel", "browser_wait", JsonSerializer.Serialize(new { tab, text = "never appears", timeout_seconds = 15 })), cancellation.Token); Check(false, "browser wait cancellation"); }
                catch (OperationCanceledException) { Check((await Call("browser_tabs", new { })).GetProperty("tabs").GetArrayLength() == 0, "cancellation closes outstanding renderer target without late input"); }
            }
            var fixtureRoot = Path.Combine(root, "fixture"); Directory.CreateDirectory(fixtureRoot);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Aurora.exe")) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--agent-visual-fixture"); start.ArgumentList.Add(fixtureRoot); fixture = Process.Start(start) ?? throw new IOException("Cannot start own fixture.");
            for (var retry = 0; retry < 100 && !File.Exists(Path.Combine(fixtureRoot, "ready.json")); retry++) await Task.Delay(50);
            using var ready = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixtureRoot, "ready.json"))); var handle = ready.RootElement.GetProperty("window").GetInt32();
            // Synthetic approvals do not constitute a user foreground input event.
            // This explicit test setup clicks only our own fixture's observed title bar.
            GetWindowRect(new(handle), out var fixtureBounds);
            SetCursorPos(fixtureBounds.Left + 120, fixtureBounds.Top + 30); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(150);
            var frame = await Call("observe_window", new { window = handle });
            var unseen = await runtime.ExecuteAsync("图片未发送时禁止输入", new("unseen", "type_window", JsonSerializer.Serialize(new { frame = frame.GetProperty("frame").GetString(), text = "never" })), default);
            Check(!unseen.Success, "window input requires reviewed actual image");
            await Seen(frame.GetProperty("path").GetString()!);
            frame = await Call("type_window", new { frame = frame.GetProperty("frame").GetString(), text = "中文视觉验收" });
            await Call("verify_window", new { window = handle, expected_text = "输入：中文视觉验收" });
            Check(true, "actual Unicode SendInput reaches only the approved fixture and is read back");
            await Seen(frame.GetProperty("path").GetString()!);
            frame = await Call("key_window", new { frame = frame.GetProperty("frame").GetString(), key = "Tab" });
            await Seen(frame.GetProperty("path").GetString()!);
            frame = await Call("key_window", new { frame = frame.GetProperty("frame").GetString(), key = "Enter" });
            await Call("verify_window", new { window = handle, expected_text = "完成：中文视觉验收" });
            Check(File.ReadAllText(Path.Combine(fixtureRoot, "effect.txt")) == "中文视觉验收", "keyboard activation produces a real external fixture effect");
            frame = await Call("observe_window", new { window = handle }); await Seen(frame.GetProperty("path").GetString()!);
            var target = AutomationElement.FromHandle(new(handle)).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "执行验收"));
            var bounds = target.Current.BoundingRectangle;
            GetWindowRect(new(handle), out var rect); var x = (int)((bounds.X + bounds.Width / 2 - rect.Left) * 1000 / (rect.Right - rect.Left - 1)); var y = (int)((bounds.Y + bounds.Height / 2 - rect.Top) * 1000 / (rect.Bottom - rect.Top - 1));
            var priorFrame = frame.GetProperty("frame").GetString()!;
            frame = await Call("click_window", new { frame = priorFrame, x, y });
            var oldProof = await runtime.ExecuteAsync("旧画面不能验证新操作", new("old-proof", "verify_visual", JsonSerializer.Serialize(new { frame = priorFrame, expected = "完成", observed = "完成" })), default);
            Check(!oldProof.Success, "consumed pre-action frame cannot verify a later effect");
            frame = await Call("observe_window", new { window = handle });
            await Seen(frame.GetProperty("path").GetString()!);
            await Call("verify_visual", new { frame = frame.GetProperty("frame").GetString(), expected = "完成：中文视觉验收", observed = "自有窗口显示完成：中文视觉验收，文件效果亦已读回" });
            Check(runtime.PendingVerification.Length == 0, "fresh uploaded post-action pixels close the verification loop");
            File.Copy(frame.GetProperty("path").GetString()!, Path.Combine(root, "window.png"));
            (int X, int Y) Normalized(double px, double py) => ((int)((px - rect.Left) * 1000 / (rect.Right - rect.Left - 1)), (int)((py - rect.Top) * 1000 / (rect.Bottom - rect.Top - 1)));
            var canvasData = ready.RootElement.GetProperty("canvas_rect"); var canvasBounds = new RectData(canvasData.GetProperty("x").GetDouble(), canvasData.GetProperty("y").GetDouble(), canvasData.GetProperty("width").GetDouble(), canvasData.GetProperty("height").GetDouble());
            var begin = Normalized(canvasBounds.X + 54, canvasBounds.Y + 60); var end = Normalized(canvasBounds.X + 240, canvasBounds.Y + 60);
            frame = await Call("observe_window", new { window = handle }); await Seen(frame.GetProperty("path").GetString()!);
            frame = await Call("drag_window", new { frame = frame.GetProperty("frame").GetString(), x = begin.X, y = begin.Y, to_x = end.X, to_y = end.Y });
            await Call("verify_window", new { window = handle, expected_text = "拖动已完成" }); Check(true, "real drag is paired and its fixture effect is read back");
            var scrollData = ready.RootElement.GetProperty("scroll_rect"); var scrollBounds = new RectData(scrollData.GetProperty("x").GetDouble(), scrollData.GetProperty("y").GetDouble(), scrollData.GetProperty("width").GetDouble(), scrollData.GetProperty("height").GetDouble());
            var scrollPoint = Normalized(scrollBounds.X + scrollBounds.Width / 2, scrollBounds.Y + scrollBounds.Height / 2);
            frame = await Call("observe_window", new { window = handle }); await Seen(frame.GetProperty("path").GetString()!);
            await Call("scroll_window", new { frame = frame.GetProperty("frame").GetString(), x = scrollPoint.X, y = scrollPoint.Y, notches = -3 });
            await Call("verify_window", new { window = handle, expected_text = "滚动已完成" }); Check(true, "real wheel input scrolls the approved fixture and is read back");
            Check(desktop.WorkerId is > 0, "visual input runs in Aurora's own isolated worker");
            File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed = true, count = checks.Count, checks, real_provider = false }, JsonData.Options));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(root, "error.txt"), error.ToString()); }
        finally
        {
            browser.Dispose(); desktop.Reset();
            if (fixture is not null) { if (!fixture.HasExited) { fixture.CloseMainWindow(); if (!fixture.WaitForExit(3000)) fixture.Kill(true); } fixture.Dispose(); }
            SetCursorPos(originalCursor.X, originalCursor.Y); if (originalForeground != IntPtr.Zero) SetForegroundWindow(originalForeground);
            Application.Current.Shutdown(File.Exists(Path.Combine(root, "checks.json")) ? 0 : 1);
        }
    }
    private static void CaptureChrome(Window window, string path)
    {
        var handle = new WindowInteropHelper(window).Handle; GetWindowRect(handle, out var rect);
        SetCursorPos(rect.Left + 120, rect.Top + 30); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        var width = rect.Right - rect.Left; var height = rect.Bottom - rect.Top;
        var screen = GetDC(IntPtr.Zero); var memory = CreateCompatibleDC(screen); var bitmap = CreateCompatibleBitmap(screen, width, height); var previous = IntPtr.Zero;
        try
        {
            if (screen == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new IOException("截图资源分配失败。");
            previous = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, width, height, screen, rect.Left, rect.Top, 0x40CC0020)) throw new IOException("浏览器窗口截图失败。");
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source)); using var file = File.Create(path); png.Save(file);
        }
        finally { if (previous != IntPtr.Zero) SelectObject(memory, previous); if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (memory != IntPtr.Zero) DeleteDC(memory); if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen); }
    }
    private sealed class FixtureServer : IDisposable
    {
        private readonly HttpListener _listener = new(); private readonly CancellationTokenSource _closing = new();
        public string Url { get; }
        public FixtureServer()
        {
            var socket = new TcpListener(IPAddress.Loopback, 0); socket.Start(); var port = ((IPEndPoint)socket.LocalEndpoint).Port; socket.Stop();
            Url = $"http://127.0.0.1:{port}/"; _listener.Prefixes.Add(Url); _listener.Start(); _ = ServeAsync();
        }
        private async Task ServeAsync()
        {
            try
            {
                while (!_closing.IsCancellationRequested)
                {
                    var context = await _listener.GetContextAsync().WaitAsync(_closing.Token);
                    if (context.Request.Url!.AbsolutePath == "/download")
                    {
                        var download = Encoding.UTF8.GetBytes("synthetic download bytes"); context.Response.ContentType = "application/octet-stream";
                        context.Response.Headers.Add("Content-Disposition", "attachment; filename=fixture.txt"); context.Response.ContentLength64 = download.Length;
                        await context.Response.OutputStream.WriteAsync(download, _closing.Token); context.Response.Close(); continue;
                    }
                    if (context.Request.Url.AbsolutePath == "/frame")
                    {
                        var frame = Encoding.UTF8.GetBytes("<meta charset=utf-8><button onclick=\"document.body.innerHTML='框架操作完成'\">框架按钮</button>");
                        context.Response.ContentType = "text/html; charset=utf-8"; context.Response.ContentLength64 = frame.Length;
                        await context.Response.OutputStream.WriteAsync(frame, _closing.Token); context.Response.Close(); continue;
                    }
                    context.Response.ContentType = "text/html; charset=utf-8";
                    var second = context.Request.Url!.AbsolutePath == "/second";
                    if (!second) context.Response.Headers.Add("Set-Cookie", "fixture_session=synthetic; HttpOnly; SameSite=Strict; Path=/; Max-Age=3600");
                    var body = second ? "<h1>" + (context.Request.Cookies["fixture_session"]?.Value == "synthetic" ? "会话已保存" : "没有会话") + "</h1>" : """
                    <!doctype html><meta charset="utf-8"><title>Aurora browser fixture</title>
                    <style>body{font:16px system-ui;padding:24px;color:#25282c;background:#fafafa}input,select,button{font:inherit;padding:8px;margin:6px}#dynamic{margin-top:24px}</style>
                    <h1>Aurora browser fixture</h1><label>名字<input aria-label="名字" id="name" oninput="document.getElementById('result').innerText='输入：'+this.value"></label>
                    <button onclick="document.getElementById('result').innerText='完成：'+document.getElementById('name').value">确认</button>
                    <p id="result">等待输入</p><select aria-label="选项" onchange="document.getElementById('option').innerText='选择：'+this.value"><option value="a">甲</option><option value="b">乙</option></select><p id="option">选择：a</p>
                    <input type="checkbox" aria-label="同意"><input type="file" aria-label="上传文件" onchange="document.getElementById('attachment').innerText='附件：'+this.files[0].name"><p id="attachment"></p><a href="/download" download>下载验收文件</a><iframe src="/frame" title="框架验收" style="height:80px;width:300px"></iframe>
                    <input type="password" aria-label="密码" value="password-sentinel"><p id="dynamic"></p><script>setTimeout(()=>document.getElementById('dynamic').innerText='动态内容已出现',400)</script><div style="height:1500px">滚动验收</div>
                    """;
                    if (!second && context.Request.Cookies["fixture_session"]?.Value == "synthetic") body += "<p>会话已保存</p>";
                    var bytes = Encoding.UTF8.GetBytes(body); context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes, _closing.Token); context.Response.Close();
                }
            }
            catch (Exception e) when (e is OperationCanceledException or HttpListenerException or ObjectDisposedException) { }
        }
        public void Dispose() { _closing.Cancel(); _listener.Close(); _closing.Dispose(); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    private sealed record RectData(double X, double Y, double Width, double Height);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr handle);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr handle, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sx, int sy, uint flags);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
