using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Browser view acceptance uses injected results; real HTTP/callback acceptance is in GatewayChecks.
internal static class GatewayConnectionProbe
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr handle, uint command);
    private static bool Above(Window child, Window owner)
    {
        var childHandle = new System.Windows.Interop.WindowInteropHelper(child).Handle;
        for (var handle = GetWindow(new System.Windows.Interop.WindowInteropHelper(owner).Handle, 3); handle != IntPtr.Zero; handle = GetWindow(handle, 3))
            if (handle == childHandle) return true;
        return false;
    }
    internal static async Task RunAsync(string output, MainWindow main, string dataRoot)
    {
        Directory.CreateDirectory(output); var checks = new List<string>();
        try
        {
            void Check(bool valid, string label) { if (!valid) throw new InvalidOperationException(label); checks.Add(label); }
            async Task Render() => await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            void Capture(FrameworkElement element, string name)
            {
                element.UpdateLayout(); if (element is Window window) element = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
            }
            var secret = AccountProtocol.SessionPrefix + new string('a', 43); var loginCalls = 0; var logoutCalls = 0; var route = 0; var offline = false;
            TaskCompletionSource<AccountLoginReply>? delayed = null; CancellationToken lastCancellation = default;
            AccountLoginReply Reply() => new(secret, "小白 Aurora", DateTimeOffset.UtcNow.AddDays(30), new("fixture", "test", DateTimeOffset.UtcNow.AddDays(90), ["light", "pro"], 100000, 123, 0, false));
            Task<AccountLoginReply> Login(Uri endpoint, CancellationToken cancellation)
            {
                Check(endpoint == GatewaySettings.PublishedEndpoint, "login always uses published HTTPS endpoint without an address field");
                loginCalls++; lastCancellation = cancellation;
                if (offline) throw new System.Net.Http.HttpRequestException("fixture offline");
                return delayed?.Task ?? Task.FromResult(Reply());
            }
            Task Logout(GatewaySettings settings, CancellationToken cancellation) { logoutCalls++; return Task.CompletedTask; }
            IPlanner Create(GatewaySettings? settings) => new RoutePlanner(settings is null ? "default" : "route-" + ++route);
            var publications = 0;
            void Published(GatewaySettings? settings)
            {
                Check(GatewaySettings.Load(dataRoot) == settings, "optional version report observes only committed credentials");
                publications++;
            }
            main.BindGatewayConnection(dataRoot, Create, Login, Logout, connectionPublished: Published); main.Request.Text = "保留草稿"; var count = main.ChatHistory.Count;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(350); await Render(); Capture(main, "entry");
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render();
            Check(main.MoreFunctions.IsVisible && main.TokenSettings.IsVisible && main.TokenSettings.IsEnabled, "expanded login entry is available in more functions");
            main.MoreFunctionsMenu.IsOpen = false;
            var dialog = main.OpenGatewayConnection(false)!; await Render(); Capture(dialog, "empty");
            Check(dialog.Owner == main, "login belongs to its main window");
            main.Topmost = true; main.Activate(); await Render();
            Check(Above(dialog, main), "login remains above pinned main window after owner activation");
            Check(ReferenceEquals(main.OpenGatewayConnection(), dialog), "reopening pinned login reuses existing window");
            main.Topmost = false; main.Activate(); await Render();
            Check(Above(dialog, main), "login remains above owner after unpinning");
            dialog.Close(); main.Topmost = true;
            dialog = main.OpenGatewayConnection(false)!; await Render();
            Check(dialog.Owner == main && Above(dialog, main), "opening login over an already pinned owner preserves native z order");
            var origin = dialog.PointToScreen(new Point());
            var edge = dialog.PointToScreen(new Point(dialog.ActualWidth, dialog.ActualHeight));
            using (var screen = new System.Drawing.Bitmap((int)Math.Ceiling(edge.X - origin.X), (int)Math.Ceiling(edge.Y - origin.Y)))
            {
                using var graphics = System.Drawing.Graphics.FromImage(screen);
                graphics.CopyFromScreen((int)origin.X, (int)origin.Y, 0, 0, screen.Size);
                screen.Save(Path.Combine(output, "pinned-login-screen.png"));
            }
            main.Topmost = false;
            await LoginChromeProbe.CheckAsync(dialog, output, Check);
            Check(main.OpenGatewayConnection(false) == dialog, "reopening uses existing account view");
            Check(loginCalls == 0 && dialog.ConnectionFields.Visibility == Visibility.Collapsed && main.TokenSettings.Header.ToString() == "登录", $"login entry presents choice without opening browser (calls={loginCalls}, fields={dialog.ConnectionFields.Visibility}, header={main.TokenSettings.Header})");
            dialog.SelectMode(false);
            Check(!dialog.ApiKeyInput.IsVisible, "account mode contains no visible password field");
            Check(dialog.FindName("EndpointInput") is null, "login exposes no server address control");
            await dialog.SaveAsync(); var saved = GatewaySettings.Load(dataRoot)!;
            Check(saved.Username == "小白 Aurora" && saved.Token == secret && dialog.ConnectionStatus.Text.Contains("已登录 小白 Aurora"), "browser result saves Chinese nickname with original casing and credential");
            Check(publications == 1, "successful login publishes version observer once after save");
            var serialized = File.ReadAllText(Path.Combine(dataRoot, "gateway.json"));
            Check(!serialized.Contains(secret), "only DPAPI protected credential persists");
            Check(main.Request.Text == "保留草稿" && main.ChatHistory.Count == count, "account flow preserves draft and stays out of chat");
            Check((await main.RunRequestAsync("验证连接")).Plan?.Reply == "route-1", "returned login supplies next-request planner"); Capture(dialog, "saved");
            var before = File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")); offline = true; await dialog.SaveAsync(); offline = false;
            Check(before.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"))) && dialog.ConnectionStatus.Text.Contains("无法连接"), "failed browser login preserves previous profile");
            dialog.Close(); delayed = new(TaskCreationOptions.RunContinuationsAsynchronously); dialog = main.OpenGatewayConnection(true)!; await Render();
            Check(loginCalls == 3 && !dialog.SaveConnection.IsEnabled && !dialog.Disconnect.IsEnabled, "choosing account starts browser login and disables conflicts");
            Capture(dialog, "waiting"); dialog.TitleBarClose.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!dialog.TitleMarkRotation.HasAnimatedProperties, "caption close removes title mark animation clock");
            Check(lastCancellation.IsCancellationRequested, "closing view cancels the active browser flow"); delayed.SetResult(Reply()); await Task.Delay(200); delayed = null;
            Check(before.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"))), "late browser result cannot replace saved profile");
            delayed = new(TaskCreationOptions.RunContinuationsAsynchronously); dialog = main.OpenGatewayConnection(false)!;
            var cancelPending = dialog.SaveAsync(); dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            delayed.SetCanceled(lastCancellation); await cancelPending; delayed = null;
            Check(dialog.IsVisible && dialog.Disconnect.IsEnabled && dialog.ConnectionStatus.Text.Contains("已取消"), "canceling browser login keeps saved account accessible for logout"); dialog.Close();
            var legacy = Path.Combine(output, "legacy"); var legacyToken = "aurora_" + new string('b', 43);
            GatewaySettings.Save(legacy, GatewaySettings.Create("https://legacy.invalid/", legacyToken));
            Check(GatewaySettings.Load(legacy)?.Token == legacyToken, "legacy encrypted profiles remain readable");
            var blocked = Path.Combine(output, "blocked"); File.WriteAllText(blocked, "fixture"); main.BindGatewayConnection(blocked, Create, Login, Logout, connectionPublished: _ => publications++);
            dialog = main.OpenGatewayConnection(false)!; await dialog.SaveAsync();
            Check(dialog.ConnectionStatus.Text.Contains("原连接保留") && (await main.RunRequestAsync("保存失败")).Plan?.Reply == "route-1", "storage failure never publishes candidate planner");
            Check(publications == 1, "failed credential save never starts optional version reporting");
            dialog.Close(); main.BindGatewayConnection(dataRoot, Create, Login, Logout); dialog = main.OpenGatewayConnection(false)!;
            await dialog.DisconnectAsync(); Check(logoutCalls == 1 && GatewaySettings.Load(dataRoot) is null, "logout revokes server session before clearing local profile");
            Check((await main.RunRequestAsync("退出后")).Plan?.Reply == "default", "logout publishes unconfigured planner"); dialog.Close();
            File.WriteAllText(Path.Combine(dataRoot, "gateway.json"), "{invalid"); dialog = main.OpenGatewayConnection(false)!;
            Check(dialog.Disconnect.IsEnabled && dialog.ConnectionStatus.Text.Contains("重新连接"), "malformed profile remains repairable");
            await dialog.SaveAsync(); Check(GatewaySettings.Load(dataRoot)?.Username == "小白 Aurora", "browser login repairs malformed profile"); dialog.Close();
            var expired = GatewaySettings.Create("https://example.invalid/", secret, "jacky", DateTimeOffset.UtcNow.AddMinutes(-1)); GatewaySettings.Save(dataRoot, expired);
            dialog = main.OpenGatewayConnection(false)!; Check(dialog.ConnectionStatus.Text.Contains("已到期"), "expired profile is clearly identified"); dialog.Close();
            var key = ApiKeyProtocol.Prefix + new string('k',43); var inspectCalls = 0; var keyOffline = false;
            TaskCompletionSource<TokenInfo>? pendingKey = null; CancellationToken keyCancellation = default;
            Task<TokenInfo> Inspect(GatewaySettings settings, CancellationToken cancellation)
            {
                inspectCalls++; keyCancellation = cancellation;
                if (keyOffline) throw new System.Net.Http.HttpRequestException("fixture");
                return pendingKey?.Task ?? Task.FromResult(Reply().Quota);
            }
            main.BindGatewayConnection(dataRoot, Create, Login, Logout, Inspect); dialog = main.OpenGatewayConnection()!;
            var browserBeforeKey = loginCalls; dialog.UseApiKey.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(); Capture(dialog,"api-key-empty");
            Check(loginCalls == browserBeforeKey && dialog.ApiKeyInput.IsVisible && dialog.SaveConnection.Content.ToString() == "登录使用", "choosing API key reveals masked input without browser login");
            dialog.ApiKeyInput.Password = "invalid"; await dialog.SaveAsync();
            Check(inspectCalls == 0 && dialog.ApiKeyInput.Password.Length == 0, "invalid key rejected and input cleared before HTTP");
            dialog.ApiKeyInput.Password = key; await dialog.SaveAsync(); var keySaved = GatewaySettings.Load(dataRoot)!;
            Check(keySaved.Token == key && keySaved.Username is null && dialog.ConnectionStatus.Text.Contains("API key"), "valid key connects without account identity");
            Check(!File.ReadAllText(Path.Combine(dataRoot,"gateway.json")).Contains(key) && dialog.ApiKeyInput.Password.Length == 0, "key is DPAPI protected and removed from input"); Capture(dialog,"api-key-saved");
            var keyBytes = File.ReadAllBytes(Path.Combine(dataRoot,"gateway.json")); keyOffline = true; dialog.ApiKeyInput.Password = key; await dialog.SaveAsync(); keyOffline=false;
            Check(keyBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot,"gateway.json"))), "key validation failure preserves prior connection");
            dialog.Close(); pendingKey = new(TaskCreationOptions.RunContinuationsAsynchronously); dialog = main.OpenGatewayConnection()!; dialog.SelectMode(true); dialog.ApiKeyInput.Password=key;
            var pending = dialog.SaveAsync(); dialog.Close(); pendingKey.SetResult(Reply().Quota); await pending; pendingKey = null;
            Check(keyCancellation.IsCancellationRequested && keyBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot,"gateway.json"))), "closing key query cancels and rejects late publication");
            pendingKey = new(TaskCreationOptions.RunContinuationsAsynchronously); dialog = main.OpenGatewayConnection()!; dialog.SelectMode(true); dialog.ApiKeyInput.Password=key;
            pending = dialog.SaveAsync(); dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pendingKey.SetResult(Reply().Quota); await pending; pendingKey=null;
            Check(dialog.IsVisible && keyCancellation.IsCancellationRequested && dialog.ApiKeyInput.Password.Length == 0 && keyBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot,"gateway.json"))), "canceling key query clears input and preserves saved profile"); dialog.Close();
            main.BindGatewayConnection(blocked,Create,Login,Logout,Inspect); dialog = main.OpenGatewayConnection()!; dialog.SelectMode(true); dialog.ApiKeyInput.Password=key;
            var logoutBeforeFailure = logoutCalls; await dialog.SaveAsync();
            Check(logoutCalls == logoutBeforeFailure && dialog.ConnectionStatus.Text.Contains("原连接保留") && keyBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot,"gateway.json"))), "key save failure keeps original profile and never revokes user key"); dialog.Close(); main.BindGatewayConnection(dataRoot,Create,Login,Logout,Inspect);
            dialog = main.OpenGatewayConnection()!; Check(dialog.ConnectionStatus.Text.Contains("API key"), "saved key restores without account login");
            var logoutBeforeKey = logoutCalls; await dialog.DisconnectAsync();
            Check(logoutCalls == logoutBeforeKey && GatewaySettings.Load(dataRoot) is null, "disconnecting key clears local profile without revoking user key"); dialog.Close();
            var busy = new BusyPlanner(); main.BindGatewayConnection(dataRoot, _ => busy, Login, Logout); main.ApplyGatewayConnection(null);
            var active = main.RunRequestAsync("等待"); await Render();
            Check(main.IsBusy && !main.TokenSettings.IsEnabled && main.OpenGatewayConnection() is null, "AI request disables login replacement");
            await main.RunRequestAsync("取消"); await active; await Task.Delay(100); Check(main.TokenSettings.IsEnabled, "account re-enables after cancellation");
            dialog = main.OpenGatewayConnection(false)!;
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "closed.json"), JsonSerializer.Serialize(new { dialog_closed = !dialog.IsVisible }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "connection.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, real_password_used = false, real_model_called = false }, JsonData.Options)); main.Close();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private static IEnumerable<DependencyObject> FindControls(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { var child = VisualTreeHelper.GetChild(root, index); yield return child; foreach (var descendant in FindControls(child)) yield return descendant; }
    }
    private sealed class RoutePlanner(string route) : IPlanner
    { public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) => Task.FromResult(new ActionPlan(route, [])); }
    private sealed class BusyPlanner : IPlanner
    { public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) { await Task.Delay(Timeout.Infinite, cancellation); return new("unreachable", []); } }
}
