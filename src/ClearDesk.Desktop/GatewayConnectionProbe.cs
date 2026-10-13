using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Uses only an isolated profile, synthetic credentials and replaceable network responses.
internal static class GatewayConnectionProbe
{
    internal static async Task RunAsync(string output, MainWindow main, string dataRoot)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        try
        {
            void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException(label); checks.Add(label); }
            async Task Render() { await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle); }
            void Capture(FrameworkElement element, string name)
            {
                element.UpdateLayout();
                if (element is Window window) element = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(element);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
            }
            var token = "aurora_" + new string('a', 43);
            var verifyCalls = 0;
            var route = 0;
            var failNetwork = false;
            TaskCompletionSource<TokenInfo>? delayed = null;
            TokenInfo Info() => new("fixture", "test", DateTimeOffset.UtcNow.AddDays(30), ["light", "pro"], 100000, 123, 0, false);
            Task<TokenInfo> Verify(GatewaySettings settings, CancellationToken cancellation)
            {
                verifyCalls++;
                if (failNetwork) throw new System.Net.Http.HttpRequestException("synthetic offline");
                return delayed?.Task ?? Task.FromResult(Info());
            }
            IPlanner Create(GatewaySettings? settings) => new RoutePlanner(settings is null ? "default" : "route-" + ++route);
            main.BindGatewayConnection(dataRoot, Create, Verify);
            main.Request.Text = "保留草稿";
            var historyCount = main.ChatHistory.Count;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(350); await Render();
            File.WriteAllText(Path.Combine(output, "entry-state.json"), JsonSerializer.Serialize(new { expanded = main.HistoryExpanded, visible = main.TokenSettings.IsVisible, enabled = main.TokenSettings.IsEnabled, menu_enabled = main.TokenSettingsMenu.IsEnabled, height = main.PresentedHeight, busy = main.IsBusy }, JsonData.Options));
            Check(main.HistoryExpanded && main.TokenSettings.IsVisible && main.TokenSettings.IsEnabled && main.TokenSettingsMenu.IsEnabled, "expanded button and compact context menu expose token settings");
            Check(main.LightVariant.ActualWidth >= 110 && main.ProVariant.ActualWidth >= 110 && main.TokenSettings.ActualWidth >= 40, "connection entry leaves readable model controls");
            var panel = main.CapturePanel();
            var panelEncoder = new PngBitmapEncoder(); panelEncoder.Frames.Add(BitmapFrame.Create(panel));
            using (var file = File.Create(Path.Combine(output, "entry.png"))) panelEncoder.Save(file);
            main.TokenSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = Application.Current.Windows.OfType<GatewayConnectionWindow>().Single();
            await Render(); Capture(dialog, "empty");
            Check(main.OpenGatewayConnection() == dialog && Application.Current.Windows.OfType<GatewayConnectionWindow>().Count() == 1, "opening settings twice reuses one window");
            Check(dialog.TokenInput.Password.Length == 0 && !dialog.Disconnect.IsEnabled, "empty profile does not expose or invent a credential");
            dialog.EndpointInput.Text = "http://111.229.103.70/"; dialog.TokenInput.Password = token;
            await dialog.SaveAsync();
            Check(verifyCalls == 0 && !File.Exists(Path.Combine(dataRoot, "gateway.json")), "remote plaintext address rejected before network and storage");
            Capture(dialog, "invalid");
            dialog.EndpointInput.Text = "https://example.invalid/"; dialog.TokenInput.Password = "wrong";
            await dialog.SaveAsync();
            Check(verifyCalls == 0 && !File.Exists(Path.Combine(dataRoot, "gateway.json")), "invalid token rejected without modifying profile");
            dialog.TokenInput.Password = token;
            await dialog.SaveAsync();
            var saved = GatewaySettings.Load(dataRoot);
            Check(saved?.Token == token && saved.Endpoint.AbsoluteUri == "https://example.invalid/", "CurrentUser DPAPI configuration survives a new reader");
            Check(!File.ReadAllText(Path.Combine(dataRoot, "gateway.json")).Contains(token) && !saved!.ToString().Contains(token), "stored configuration and diagnostic string do not contain raw token");
            Check(dialog.TokenInput.Password.Length == 0 && dialog.ConnectionStatus.Text.Contains("已保存") && dialog.Disconnect.IsEnabled, "verified save clears password and displays observed success");
            Capture(dialog, "saved");
            Check(main.Request.Text == "保留草稿" && main.ChatHistory.Count == historyCount, "settings do not enter chat or replace the draft");
            var firstRoute = await main.RunRequestAsync("验证当前连接");
            Check(firstRoute.Plan?.Reply == "route-1", "saved connection immediately supplies the next request planner");
            dialog.EndpointInput.Text = "https://other.invalid/";
            await dialog.SaveAsync();
            Check(GatewaySettings.Load(dataRoot) is { } retained && retained.Token == token && retained.Endpoint.Host == "other.invalid", "blank password preserves saved token when changing address");
            var before = File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"));
            failNetwork = true; dialog.TokenInput.Password = "aurora_" + new string('b', 43);
            await dialog.SaveAsync(); failNetwork = false;
            Check(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")).SequenceEqual(before) && dialog.ConnectionStatus.Text.Contains("无法连接"), "network failure preserves existing persisted connection");
            dialog.Close();
            dialog = main.OpenGatewayConnection()!;
            await Render();
            Check(dialog.TokenInput.Password.Length == 0 && dialog.EndpointInput.Text.Contains("other.invalid"), "reopening settings restores endpoint without revealing token");
            delayed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            dialog.TokenInput.Password = "aurora_" + new string('c', 43);
            var pendingSave = dialog.SaveAsync();
            Check(!dialog.SaveConnection.IsEnabled && !dialog.EndpointInput.IsEnabled && !dialog.Disconnect.IsEnabled, "verification disables conflicting edits");
            dialog.Close(); delayed.SetResult(Info()); await pendingSave; delayed = null;
            Check(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")).SequenceEqual(before) && dialog.TokenInput.Password.Length == 0, "closing cancels a late verification and clears password without saving");
            var legacy = Path.Combine(output, "legacy"); Directory.CreateDirectory(legacy);
            using (var json = JsonDocument.Parse(before))
            {
                File.WriteAllBytes(Path.Combine(legacy, "gateway-token.bin"), Convert.FromBase64String(json.RootElement.GetProperty("protected_token").GetString()!));
                File.WriteAllText(Path.Combine(legacy, "gateway.json"), "{\"endpoint\":\"https://legacy.invalid/\"}");
            }
            Check(GatewaySettings.Load(legacy) is { } old && old.Token == token && old.Endpoint.Host == "legacy.invalid", "legacy script endpoint and DPAPI file remain compatible");
            try { GatewaySettings.Save(dataRoot, new(new Uri("http://remote.invalid/"), token)); throw new Exception("validation missing"); }
            catch (ArgumentException) { Check(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")).SequenceEqual(before), "invalid save retains previous atomic configuration"); }
            try { GatewaySettings.Save(dataRoot, new(new Uri("https://long.invalid/" + new string('x', 4096)), token)); throw new Exception("size guard missing"); }
            catch (ArgumentException) { Check(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")).SequenceEqual(before), "configuration too large to reload is rejected before commit"); }
            var blocked = Path.Combine(output, "blocked"); File.WriteAllText(blocked, "fixture");
            main.BindGatewayConnection(blocked, Create, Verify);
            dialog = main.OpenGatewayConnection()!; dialog.EndpointInput.Text = "https://blocked.invalid/"; dialog.TokenInput.Password = token;
            await dialog.SaveAsync();
            var afterFailure = await main.RunRequestAsync("验证保存失败的连接");
            Check(afterFailure.Plan?.Reply == "route-2" && dialog.ConnectionStatus.Text.Contains("原连接保留"), "storage failure leaves active planner unchanged");
            dialog.Close(); main.BindGatewayConnection(dataRoot, Create, Verify);
            dialog = main.OpenGatewayConnection()!;
            dialog.DisconnectNow();
            Check(GatewaySettings.Load(dataRoot) is null && !dialog.Disconnect.IsEnabled, "disconnect disables configuration");
            Check((await main.RunRequestAsync("验证断开连接")).Plan?.Reply == "default", "disconnect restores original planner path");
            dialog.Close();
            File.WriteAllText(Path.Combine(dataRoot, "gateway.json"), "{invalid");
            dialog = main.OpenGatewayConnection()!;
            Check(dialog.ConnectionStatus.Text.Contains("重新设置") && dialog.Disconnect.IsEnabled, "malformed configuration remains repairable through settings");
            dialog.EndpointInput.Text = "https://repaired.invalid/"; dialog.TokenInput.Password = token;
            await dialog.SaveAsync();
            Check(GatewaySettings.Load(dataRoot)?.Endpoint.Host == "repaired.invalid", "verified settings repair malformed configuration");
            dialog.Close();
            File.WriteAllText(Path.Combine(dataRoot, "gateway.json"), "{invalid");
            dialog = main.OpenGatewayConnection()!; dialog.DisconnectNow(); dialog.Close();
            Check(GatewaySettings.Load(dataRoot) is null, "broken connection can also be explicitly disconnected");
            var busy = new BusyPlanner(); main.BindGatewayConnection(dataRoot, _ => busy, Verify); main.ApplyGatewayConnection(null);
            var activeRequest = main.RunRequestAsync("等待中的测试请求");
            await Render();
            Check(main.IsBusy && !main.TokenSettings.IsEnabled && !main.TokenSettingsMenu.IsEnabled && main.OpenGatewayConnection() is null, "busy request disables connection entry");
            try { main.ApplyGatewayConnection(new(new Uri("https://busy.invalid/"), token)); throw new Exception("busy guard missing"); }
            catch (InvalidOperationException) { Check(GatewaySettings.Load(dataRoot) is null, "busy guard rejects direct configuration replacement"); }
            await main.RunRequestAsync("取消"); await activeRequest; await Task.Delay(100); await Render();
            Check(main.TokenSettings.IsEnabled && main.TokenSettingsMenu.IsEnabled, "connection entry re-enables after cancellation");
            dialog = main.OpenGatewayConnection()!; dialog.TokenInput.Password = token;
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "closed.json"), JsonSerializer.Serialize(new { dialog_closed = !dialog.IsVisible, password_cleared = dialog.TokenInput.Password.Length == 0 }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "connection.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, real_model_called = false, real_credentials_used = false }, JsonData.Options));
            main.Close();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private sealed class RoutePlanner(string route) : IPlanner
    {
        public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) => Task.FromResult(new ActionPlan(route, []));
    }
    private sealed class BusyPlanner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { await Task.Delay(Timeout.Infinite, cancellation); return new("unreachable", []); }
    }
}
