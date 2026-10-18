using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class MoreFunctionsProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X; public int Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(CursorPoint point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    private static readonly IntPtr TopMost = new(-1);
    private static async Task ClickAsync(FrameworkElement target)
    {
        var point = target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        GetCursorPos(out var original);
        var pressed = false;
        try
        {
            SetCursorPos((int)point.X, (int)point.Y);
            await Task.Delay(100);
            GetCursorPos(out var actual);
            var bounds = new System.Windows.Rect(target.PointToScreen(new Point()), target.PointToScreen(new Point(target.ActualWidth, target.ActualHeight)));
            if (!bounds.Contains(new Point(actual.X, actual.Y)))
                throw new InvalidOperationException($"Mouse fixture cursor unavailable: requested {point}, actual {actual.X},{actual.Y}");
            _ = GetWindowThreadProcessId(WindowFromPoint(actual), out var process);
            if (process != Environment.ProcessId) throw new InvalidOperationException($"Mouse fixture target is occluded: target {bounds}, process {process}, own {Environment.ProcessId}.");
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            pressed = true;
            await Task.Delay(60);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            pressed = false;
            await Task.Delay(150);
        }
        finally { if (pressed) mouse_event(4, 0, 0, 0, UIntPtr.Zero); SetCursorPos(original.X, original.Y); }
    }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("Menu smoke does not execute desktop actions.");
    }
    private sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new("", []); }
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) => Reply(request, cancellation);
    }
    internal static async Task RunAsync(string output, bool nativeMouse = true)
    {
        Directory.CreateDirectory(output); var checks = new List<string>();
        MainWindow? main = null; WidgetHost? host = null;
        var inputTrace = new List<object>();
        System.Windows.Input.PreProcessInputEventHandler? traceInput = null;
        void Trace(string phase, System.Windows.Input.MouseButtonEventArgs? input = null)
        {
            if (main is null) return;
            inputTrace.Add(new { phase, timestamp = input?.Timestamp, clicks = input?.ClickCount, open = main.MoreFunctionsMenu.IsOpen,
                hit = main.MoreFunctions.IsHitTestVisible, clean = main.MoreGestureClean, pressed = System.Windows.Input.Mouse.LeftButton.ToString(),
                position = System.Windows.Input.Mouse.GetPosition(main.MoreFunctions).ToString(), source = input?.OriginalSource?.GetType().Name });
        }
        void Check(bool value, string text) { if (!value) throw new InvalidOperationException(text); checks.Add(text); }
        async Task Reject(Func<Task> action, string text)
        {
            try { await action(); throw new Exception("Expected rejection: " + text); }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or OperationCanceledException or HttpRequestException) { checks.Add(text); }
        }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout();
            BitmapSource bitmap;
            if (element == main?.ChatSurface) bitmap = main.CapturePanel();
            else
            {
                var render = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                render.Render(element); bitmap = render;
            }
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        try
        {
            var screen = new ScreenArea(0, 0, 1280, 800); var desktop = new DesktopLayer();
            host = new(new TestMusicViewSource(), desktop);
            main = new(new DesktopController(new DesktopState(1, 0, []), screen, new StateStore(Path.Combine(output, "data"), screen), host, new External()), host, new Planner(), screen, "");
            Application.Current.MainWindow = main;
            var restartCalls = 0;
            main.BindApplicationActions(() => restartCalls++, () => new UpdateWindow(_ => throw new IOException("fixture install failed"), new ClientUpdates(new HttpClient(new Handler()))));
            main.BindGatewayConnection(Path.Combine(output, "data"), _ => new Planner());
            main.MoreFunctionsMenu.Opened += (_, _) => Trace("opened");
            main.MoreFunctionsMenu.Closed += (_, _) => Trace("closed");
            main.MoreFunctions.Click += (_, _) => Trace("click");
            traceInput = (_, e) => { if (e.StagingItem.Input is System.Windows.Input.MouseButtonEventArgs input) Trace(input.RoutedEvent?.Name ?? "mouse", input); };
            System.Windows.Input.InputManager.Current.PreProcessInput += traceInput;
            main.Show(); main.Request.Text = "保留草稿";
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(main.MoreFunctions.Content.ToString() == "更多功能" && main.MoreFunctions.IsVisible, "entry uses requested name and is visible");
            Check(main.MoreFunctionsMenu.IsOpen && main.MoreFunctionsMenu.Items.OfType<MenuItem>().Select(item => item.Header.ToString()).SequenceEqual(new[] { "登录", "个性化", "窗口置顶", "恢复", "本机 API", "Light / Pro 区别", "更新", "重启", "退出Aurora" }) && main.OneClickApproval.IsVisible, "menu actions include local API while approval stays in composer");
            Check(main.TokenSettings.IsEnabled && !main.RecoverySettings.IsEnabled && !main.ControlApiSettings.IsEnabled && main.UpdateApplication.IsEnabled && main.RestartApplication.IsEnabled && main.CloseApplication.IsEnabled, "unbound API and recovery stay unavailable while connected menu actions remain available");
            Capture(main.ChatSurface, "expanded"); Capture((FrameworkElement)VisualTreeHelper.GetChild(main.MoreFunctionsMenu, 0), "menu");
            foreach (var choice in new[] { main.LightVariant, main.ProVariant })
            {
                var panel = (StackPanel)choice.Content;
                var text = panel.Children.OfType<TextBlock>().Single();
                var origin = text.TransformToAncestor(choice).Transform(new Point());
                Check(origin.X >= 0 && origin.X + text.ActualWidth <= choice.ActualWidth - 4,
                    "full mode label fits its button: " + text.Text);
            }
            Check(main.MoreFunctions.ActualWidth >= 68, "more functions retains its readable width");
            main.MoreFunctionsMenu.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(main.MoreFunctionsMenu), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            Check(!main.MoreFunctionsMenu.IsOpen, "Escape dismisses native menu");
            if (nativeMouse)
            {
            main.Left = 40; main.Top = 40; main.Topmost = true; main.Activate();
            var mainHandle = new WindowInteropHelper(main).Handle;
            if (mainHandle == IntPtr.Zero ||
                !SetWindowPos(mainHandle, TopMost, 0, 0, 0, 0, 0x0043))
                throw new InvalidOperationException("Mouse fixture could not raise its Aurora window.");
            _ = SetForegroundWindow(mainHandle);
            await Task.Delay(200);
            Check(main.MoreFunctions.IsHitTestVisible, "dismissal restores button mouse hit testing");
            for (var cycle = 0; cycle < 3; cycle++)
            {
                await ClickAsync(main.MoreFunctions);
                for (var openWait = 0; openWait < 40 && !main.MoreFunctionsMenu.IsOpen; openWait++) await Task.Delay(25);
                Check(main.MoreFunctionsMenu.IsOpen, "real mouse opens menu cycle " + cycle);
                await ClickAsync(main.MoreFunctions);
                for (var closeWait = 0; closeWait < 40 && main.MoreFunctionsMenu.IsOpen; closeWait++) await Task.Delay(25);
                Check(!main.MoreFunctionsMenu.IsOpen, "real second mouse click dismisses without reopening cycle " + cycle);
                Check(main.MoreGestureClean, "mouse release clears menu gesture guard cycle " + cycle);
                for (var captureWait = 0; captureWait < 20 && System.Windows.Input.Mouse.Captured is not null; captureWait++) await Task.Delay(25);
                Check(System.Windows.Input.Mouse.Captured is null, "menu dismissal releases mouse capture cycle " + cycle);
            }
            await ClickAsync(main.MoreFunctions);
            await ClickAsync(main.ProSidebar);
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(!main.MoreFunctionsMenu.IsOpen, "real outside click dismisses menu");
            Check(main.MoreGestureClean, "outside mouse dismissal leaves input guard clean");
            }
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check(!main.MoreFunctionsMenu.IsOpen, "second click dismisses menu");
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(350);
            Check(!main.MoreFunctionsMenu.IsOpen && main.Request.Text == "保留草稿", "collapse dismisses menu and preserves draft");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(350);
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.TokenSettings.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var login = Application.Current.Windows.OfType<GatewayConnectionWindow>().Single(); Check(login.IsVisible, "menu login opens existing account/key dialog"); login.Close(); main.MoreFunctionsMenu.IsOpen = false;

            using var handler = new Handler(); using var http = new HttpClient(handler); var updates = new ClientUpdates(http);
            Check(updates.LatestRelease == new Uri("https://nuxusaurora.cn/updates/windows/latest.json"), "default update source is domain HTTPS without a local SSH listener");
            string Metadata(string version, string? digest = null, string? url = null) => JsonSerializer.Serialize(new
            {
                tag_name = "v" + version, draft = false, prerelease = false,
                assets = new[] { new { name = ClientUpdates.AssetName, size = 1024, digest = digest ?? "sha256:" + new string('a', 64), download_path = url ?? $"updates/windows/{version}/{ClientUpdates.AssetName}" } }
            });
            using (var doc = JsonDocument.Parse(Metadata("2.0.0"))) Check(ClientUpdates.ParseRelease(doc.RootElement, new(1, 0, 0))?.Version == new Version(2, 0, 0), "new stable release is selected");
            using (var doc = JsonDocument.Parse(Metadata("2.0.0"))) Check(ClientUpdates.ParseRelease(doc.RootElement, new(1, 0, 0), new Uri("http://127.0.0.1:5599/"))?.Download == new Uri("http://127.0.0.1:5599/updates/windows/2.0.0/Aurora-win-x64.exe"), "download remains on configured tunnel origin");
            using (var doc = JsonDocument.Parse(Metadata("1.0.0"))) Check(ClientUpdates.ParseRelease(doc.RootElement, new(1, 0, 0)) is null, "same version is current");
            using (var doc = JsonDocument.Parse(Metadata("0.9.0"))) Check(ClientUpdates.ParseRelease(doc.RootElement, new(1, 0, 0)) is null, "older release cannot downgrade");
            foreach (var invalid in new[] { Metadata("2.0.0", ""), Metadata("2.0.0", url: "http://github.com/evil"), Metadata("2.0.0", url: "https://github.com/other/releases/download/v2.0.0/" + ClientUpdates.AssetName) })
                await Reject(() => { using var doc = JsonDocument.Parse(invalid); ClientUpdates.ParseRelease(doc.RootElement, new(1, 0, 0)); return Task.CompletedTask; }, "missing digest or untrusted download rejects");
            await Reject(() => updates.CheckAsync(default), "404 is unavailable release, never up to date");
            var futureVersion = new Version(ClientUpdates.CurrentVersion.Major + 1, 0, 0);
            handler.Reply = (request, _) =>
            {
                Check(request.RequestUri == updates.LatestRelease && request.Headers.Authorization is null, "update uses independent HTTPS source without Aurora credentials");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Metadata(futureVersion.ToString())) });
            };
            Check((await updates.CheckAsync(default))?.Version == futureVersion, "HTTP metadata contract works");
            var updateView = new UpdateWindow(_ => throw new IOException("fixture install failure"), updates); updateView.Show(); await Task.Delay(100);
            Check(updateView.InstallUpdate.IsVisible && updateView.UpdateStatus.Text == "发现新版本 " + futureVersion, "new release offers install and restart"); Capture((FrameworkElement)updateView.Content, "update-available"); updateView.Close();
            handler.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            updateView = new(_ => { }, updates); updateView.Show(); await Task.Delay(100);
            Check(updateView.UpdateStatus.Text == "暂无可用发布版本" && !updateView.InstallUpdate.IsVisible && updateView.CheckUpdate.IsEnabled, "unavailable release supports retry without fake success"); Capture((FrameworkElement)updateView.Content, "update-unavailable"); updateView.Close();
            handler.Reply = async (_, cancellation) => { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new(HttpStatusCode.OK); };
            updateView = new(_ => { }, updates); updateView.Show(); await Task.Delay(80); updateView.Close(); await Task.Delay(80);
            Check(updateView.OperationClean, "closing check cancels HTTP and clears operation");
            handler.Reply = (request, cancellation) => request.RequestUri == updates.LatestRelease
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Metadata(futureVersion.ToString())) })
                : WaitDownload(cancellation);
            static async Task<HttpResponseMessage> WaitDownload(CancellationToken cancellation) { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new(HttpStatusCode.OK); }
            var installCalls = 0;
            updateView = new(_ => installCalls++, updates); updateView.Show(); await Task.Delay(100);
            var pendingDownload = updateView.InstallAsync(); await Task.Delay(50); updateView.Close(); await pendingDownload;
            Check(updateView.OperationClean && installCalls == 0, "closing download cancels before installer handoff");

            var bundle = Path.Combine(output, "download-fixture.exe");
            if (!File.Exists(bundle)) throw new IOException("Provide the published single-file package as download-fixture.exe.");
            var bytes = File.ReadAllBytes(bundle);
            var current = ClientUpdates.CurrentVersion;
            var release = new ClientRelease(new(current.Major, current.Minor, current.Build), new(ClientUpdates.DefaultServer, $"updates/windows/{current.Major}.{current.Minor}.{current.Build}/{ClientUpdates.AssetName}"), bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
            handler.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
            string stage;
            using (var download = await updates.DownloadAsync(release, null, default)) { stage = download.DirectoryPath; Check(File.Exists(download.Executable), "verified x64 Aurora download is staged"); }
            Check(!Directory.Exists(stage), "unaccepted staged package is cleaned");
            await Reject(() => updates.DownloadAsync(release with { Sha256 = new string('0', 64) }, null, default), "digest mismatch blocks installation");
            await Reject(() => updates.DownloadAsync(release with { Version = new(9, 9, 9) }, null, default), "mismatched product version blocks installation");
            await Reject(() => updates.DownloadAsync(release with { Size = bytes.Length - 1 }, null, default), "download size mismatch blocks installation");
            var loose = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Aurora.exe"));
            // Published single-file smoke has no separate loose apphost fixture.
            if (loose.Length < 1024 * 1024)
            {
                handler.Reply = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(loose) });
                await Reject(() => updates.DownloadAsync(release with { Size = loose.Length, Sha256 = Convert.ToHexString(SHA256.HashData(loose)) }, null, default), "loose apphost cannot leave older DLLs active");
            }
            var restart = ApplicationLifecycle.RestartCommand(Environment.ProcessPath!, 123);
            Check(restart.ArgumentList.SequenceEqual(new[] { "--app-restart", "123" }) && !restart.UseShellExecute && restart.CreateNoWindow, "restart has explicit old-process wait and hidden helper");

            var active = main.RunRequestAsync("等待"); await Task.Delay(100);
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
            Check(main.IsBusy && !main.TokenSettings.IsEnabled && !main.UpdateApplication.IsEnabled && main.RestartApplication.IsEnabled && main.CloseApplication.IsEnabled, "busy request prevents login/update but permits controlled exit/restart");
            main.RestartApplication.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); main.RestartApplication.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); await active; await Task.Delay(100);
            Check(restartCalls == 1 && !main.IsVisible && main.MessageMotionClean && main.MoreGestureClean, "restart cancels active request then closes with clean motion and input guard");
            main = new(new DesktopController(new DesktopState(1, 0, []), screen, new StateStore(Path.Combine(output, "close-data"), screen), host, new External()), host, new Planner(), screen, "");
            Application.Current.MainWindow = main;
            main.BindApplicationActions(() => throw new IOException("fixture launch failed"), () => new UpdateWindow(_ => { }, updates)); main.Show();
            main.RestartApplication.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(main.IsVisible && main.FullFeedback.Contains("无法重启") && main.RestartApplication.IsEnabled, "failed restart keeps original window and allows retry");
            active = main.RunRequestAsync("等待"); await Task.Delay(80);
            main.CloseApplication.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); await active; await Task.Delay(80);
            Check(!main.IsVisible && main.ChatBoundsMotionClean && main.MessageMotionClean, "close cancels active request and releases presentation");
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally
        {
            if (traceInput is not null) System.Windows.Input.InputManager.Current.PreProcessInput -= traceInput;
            main?.Close(); host?.Dispose();
            File.WriteAllText(Path.Combine(output, "mouse-trace.json"), JsonSerializer.Serialize(inputTrace));
            Application.Current.Shutdown(File.Exists(Path.Combine(output, "error.txt")) ? 1 : 0);
        }
    }
}
