using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Isolated WPF and HTTP fixtures; never installs or accesses production account data.
internal static class QuickUpdateProbe
{
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("No desktop actions in update probe.");
    }
    private sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new("", []); }
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal int Downloads;
        internal byte[] Bytes = [];
        internal bool Fail;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("latest.json")) throw new InvalidOperationException("Quick update must use the detected release.");
            Downloads++;
            return Task.FromResult(new HttpResponseMessage(Fail ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
        }
    }
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); var exit = 0;
        void Check(bool condition, string text) { if (!condition) throw new InvalidOperationException(text); checks.Add(text); }
        async Task Wait(Func<bool> ready)
        {
            for (var i = 0; i < 150 && !ready(); i++) await Task.Delay(20);
            Check(ready(), "asynchronous update state settles");
        }
        async Task Render(MainWindow view)
        { await Task.Delay(350); await view.Dispatcher.InvokeAsync(view.UpdateLayout, DispatcherPriority.ApplicationIdle); }
        void Capture(MainWindow view, string name)
        {
            BitmapSource bitmap = view.CapturePanel();
            if (view.HasProSizing)
            {
                // The Light viewport crop excludes the native Pro caption and cuts its header.
                var surface = view.ChatSurface;
                var visual = new DrawingVisual();
                using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new VisualBrush(surface), null, new Rect(surface.RenderSize));
                var render = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth), (int)Math.Ceiling(surface.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                render.Render(visual); bitmap = render;
            }
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        var screen = new ScreenArea(0, 0, 1280, 800); var data = Path.Combine(output, "data");
        using var host = new WidgetHost(new TestMusicViewSource(), new DesktopLayer());
        var controller = new DesktopController(DesktopState.Initial, screen, new StateStore(data, screen), host, new External());
        using var hub = new ProjectConversationHub(AgentModePaths.DataRoot(data, AgentVariant.Pro), Path.Combine(output, "project"), controller, screen, null, (_, _) => new(new Planner()));
        var main = new MainWindow(controller, host, new Planner(), screen, "", new(data));
        MainWindow? lateMain = null;
        using var handler = new Handler(); using var http = new HttpClient(handler);
        try
        {
            Application.Current.MainWindow = main;
            main.BindAgentModes(data, _ => new Planner()); main.BindProWindowSize(new(data, "pro-chat")); main.BindProjectConversations(hub);
            var bytes = File.ReadAllBytes(Path.Combine(output, "download-fixture.exe")); handler.Bytes = bytes;
            var version = ClientUpdates.CurrentVersion;
            var release = new ClientRelease(new(version.Major, version.Minor, version.Build), new(ClientUpdates.DefaultServer, $"updates/windows/{version.Major}.{version.Minor}.{version.Build}/{ClientUpdates.AssetName}"), bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
            var installs = 0; var windows = 0; UpdateWindow? dialog = null;
            main.BindApplicationActions(() => { }, () =>
            {
                windows++;
                return dialog = new UpdateWindow(_ => installs++, new ClientUpdates(http));
            });
            var query = new TaskCompletionSource<ClientRelease?>();
            Func<CancellationToken, Task<ClientRelease?>> reply = token => query.Task.WaitAsync(token);
            var queries = 0;
            main.BindUpdateAvailability(token => { queries++; return reply(token); });
            main.Show(); await Render(main);
            Check(queries == 1 && !main.LightAccountCompact.QuickUpdateButton.IsVisible && handler.Downloads == 0, "startup checks metadata only and hides shortcut while pending");
            await main.RefreshUpdateAvailabilityAsync();
            Check(queries == 1, "overlapping metadata checks are suppressed");
            query.SetResult(release); await Wait(() => main.LightAccountCompact.QuickUpdateButton.IsVisible); await Render(main);
            var compact = main.LightAccountCompact;
            var buttonBounds = compact.QuickUpdateButton.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(compact.QuickUpdateButton.RenderSize));
            Check(buttonBounds.Right <= main.ChatSurface.ActualWidth && buttonBounds.Left >= 0 && compact.QuickUpdateButton.IsEnabled, "compact Light shortcut fits within the visible input surface");
            Check(compact.QuickUpdateButton.TransformToAncestor(compact).Transform(new Point()).X >= compact.AvatarButton.ActualWidth, "download button is to the right of the avatar");
            Capture(main, "light-compact");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.LightAccountTop.QuickUpdateButton.IsVisible && main.LightAccountTop.QuickUpdateButton.IsEnabled, "expanded Light exposes the same shortcut");
            main.Width = 360; await Render(main);
            var top = main.LightAccountTop.QuickUpdateButton;
            var topBounds = top.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(top.RenderSize));
            Check(topBounds.Right <= main.ChatSurface.ActualWidth && main.LightVariant.ActualWidth >= 95 && main.ProVariant.ActualWidth >= 88, "360-wide Light retains readable mode labels and unclipped update button");
            Capture(main, "light-expanded-narrow");
            main.SelectAgentVariant(AgentVariant.Pro, false); await Render(main);
            topBounds = top.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(top.RenderSize));
            Check(main.LightAccountTop.QuickUpdateButton.IsVisible && new Rect(main.ChatSurface.RenderSize).Contains(topBounds), "Pro exposes the update button beside its top avatar without clipping"); Capture(main, "pro");
            reply = _ => Task.FromException<ClientRelease?>(new HttpRequestException("offline"));
            await main.RefreshUpdateAvailabilityAsync();
            Check(main.LightAccountTop.QuickUpdateButton.IsVisible && handler.Downloads == 0, "failed silent check preserves known availability and never starts a download");
            reply = _ => Task.FromResult<ClientRelease?>(null); await main.RefreshUpdateAvailabilityAsync();
            Check(main.LightAccountTop.QuickUpdateButton.Visibility == Visibility.Collapsed && main.LightAccountTop.Width == 34, "current version removes shortcut and reclaims space");
            reply = _ => Task.FromResult<ClientRelease?>(release); await main.RefreshUpdateAvailabilityAsync();
            var busy = main.RunRequestAsync("wait"); await Task.Delay(100);
            Check(!main.LightAccountTop.QuickUpdateButton.IsEnabled, "active conversation disables shortcut");
            main.LightAccountTop.QuickUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(windows == 0 && handler.Downloads == 0, "shortcut command guard also blocks installation while busy");
            await main.RunRequestAsync("取消"); await busy; await Render(main);

            // Drive the real shortcut and close the modal after its automatic download reports a failure.
            handler.Fail = true;
            _ = main.Dispatcher.InvokeAsync(async () =>
            {
                await Wait(() => dialog is not null && handler.Downloads == 1 && dialog.OperationClean);
                Check(dialog!.UpdateStatus.Text.Contains("无法连接") && dialog.InstallUpdate.IsEnabled, "quick download failure retains an enabled retry action");
                dialog.Close();
            });
            main.LightAccountTop.QuickUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(windows == 1 && handler.Downloads == 1 && installs == 0 && main.LightAccountTop.QuickUpdateButton.IsEnabled, "one shortcut click automatically downloads without a second confirmation and failure permits retry");
            handler.Fail = false;
            main.LightAccountTop.QuickUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(windows == 2 && handler.Downloads == 2 && installs == 1, "one retry click verifies the package and hands it to the existing installer once");

            lateMain = new(controller, host, new Planner(), screen, "");
            var late = new TaskCompletionSource<ClientRelease?>(); CancellationToken captured = default;
            lateMain.BindUpdateAvailability(token => { captured = token; return late.Task; }); lateMain.Show(); await Task.Delay(40);
            lateMain.Close(); late.SetResult(release); await Task.Delay(40);
            Check(captured.IsCancellationRequested && lateMain.LightAccountTop.QuickUpdateButton.Visibility == Visibility.Collapsed, "closing cancels metadata checks and discards a late result even if the transport ignores cancellation");
            main.Close(); await Task.Delay(40);
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { exit = 1; File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally { lateMain?.Close(); main.Close(); Application.Current.Shutdown(exit); }
    }
}
