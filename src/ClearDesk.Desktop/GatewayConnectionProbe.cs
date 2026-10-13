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

// Isolated account-login acceptance. No production passwords or paid model calls.
internal static class GatewayConnectionProbe
{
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
            var secret = AccountProtocol.SessionPrefix + new string('a', 43); const string password = "LoginFixture!234";
            var loginCalls = 0; var logoutCalls = 0; var route = 0; var offline = false; var denied = false; var logoutOffline = false;
            AccountLoginRequest? received = null; TaskCompletionSource<AccountLoginReply>? delayed = null;
            AccountLoginReply Reply(string name = "jacky") => new(secret, name, DateTimeOffset.UtcNow.AddDays(30), new("fixture", "test", DateTimeOffset.UtcNow.AddDays(90), ["light", "pro"], 100000, 123, 0, false));
            Task<AccountLoginReply> Login(Uri endpoint, AccountLoginRequest input, CancellationToken cancellation)
            {
                loginCalls++; received = input;
                if (offline) throw new System.Net.Http.HttpRequestException("fixture offline");
                if (denied) throw new InvalidOperationException("用户名或密码不正确，或账号已停用。");
                return delayed?.Task ?? Task.FromResult(Reply(input.Username));
            }
            Task Logout(GatewaySettings settings, CancellationToken cancellation)
            { logoutCalls++; if (logoutOffline) throw new System.Net.Http.HttpRequestException("fixture offline"); return Task.CompletedTask; }
            IPlanner Create(GatewaySettings? settings) => new RoutePlanner(settings is null ? "default" : "route-" + ++route);
            main.BindGatewayConnection(dataRoot, Create, Login, Logout);
            main.Request.Text = "保留草稿"; var count = main.ChatHistory.Count;
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(350); await Render();
            Check(main.TokenSettings.Content.ToString() == "账号" && main.TokenSettingsMenu.Header.ToString() == "账号登录…", "desktop entry is account login rather than token input");
            Check(main.TokenSettings.IsVisible && main.TokenSettings.IsEnabled && main.TokenSettings.ActualWidth >= 40, "expanded account entry remains readable and enabled");
            Capture(main, "entry");
            var dialog = main.OpenGatewayConnection()!; await Render(); Capture(dialog, "empty");
            Check(main.OpenGatewayConnection() == dialog && Application.Current.Windows.OfType<GatewayConnectionWindow>().Count() == 1, "reopening uses the same account dialog");
            Check(dialog.UsernameInput.Text == "" && dialog.PasswordInput.Password == "" && !dialog.Disconnect.IsEnabled, "empty account profile invents no username or password");
            dialog.EndpointInput.Text = "http://111.229.103.70/"; dialog.UsernameInput.Text = "jacky"; dialog.PasswordInput.Password = password; await dialog.SaveAsync();
            Check(loginCalls == 0 && !File.Exists(Path.Combine(dataRoot, "gateway.json")), "remote plaintext login rejected before sending password");
            dialog.EndpointInput.Text = "https://example.invalid/"; dialog.UsernameInput.Text = "bad username"; dialog.PasswordInput.Password = password; await dialog.SaveAsync();
            Check(loginCalls == 0, "invalid username rejected before network");
            dialog.UsernameInput.Text = "jacky"; dialog.PasswordInput.Password = "short"; await dialog.SaveAsync();
            Check(loginCalls == 0 && dialog.PasswordInput.Password.Length == 0, "short password rejected and cleared");
            dialog.UsernameInput.Text = " JACKY "; dialog.PasswordInput.Password = password; await dialog.SaveAsync();
            var saved = GatewaySettings.Load(dataRoot)!;
            Check(received?.Username == "jacky" && received.Password == password && saved.Username == "jacky" && saved.Token == secret, "username/password login produces saved account connection");
            var serialized = File.ReadAllText(Path.Combine(dataRoot, "gateway.json"));
            Check(!serialized.Contains(password) && !serialized.Contains(secret) && !saved.ToString().Contains(secret), "configuration holds DPAPI credential but no password or raw session");
            Check(GatewaySettings.Load(dataRoot)?.Token == secret, "account DPAPI login state survives a new reader");
            Check(dialog.PasswordInput.Password.Length == 0 && dialog.ConnectionStatus.Text.Contains("已登录 jacky"), "successful login clears password and shows actual account");
            Capture(dialog, "saved");
            Check(main.Request.Text == "保留草稿" && main.ChatHistory.Count == count, "account operations preserve draft and stay out of chat");
            Check((await main.RunRequestAsync("验证连接")).Plan?.Reply == "route-1", "new login immediately supplies next-request planner");
            var before = File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"));
            await dialog.SaveAsync();
            Check(loginCalls == 1 && File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json")).SequenceEqual(before), "blank password cannot silently reuse a credential as login");
            denied = true; dialog.PasswordInput.Password = password; await dialog.SaveAsync(); denied = false;
            Check(dialog.ConnectionStatus.Text.Contains("用户名或密码") && dialog.PasswordInput.Password.Length == 0 && before.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"))), "wrong password leaves previous connection and clears input");
            offline = true; dialog.PasswordInput.Password = password; await dialog.SaveAsync(); offline = false;
            Check(dialog.ConnectionStatus.Text.Contains("无法连接") && before.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"))), "offline login retains original atomic profile");
            dialog.Close(); dialog = main.OpenGatewayConnection()!;
            Check(dialog.UsernameInput.Text == "jacky" && dialog.PasswordInput.Password.Length == 0, "reopening remembers username but never password");
            delayed = new(TaskCreationOptions.RunContinuationsAsynchronously); dialog.PasswordInput.Password = password; var pending = dialog.SaveAsync();
            Check(!dialog.UsernameInput.IsEnabled && !dialog.PasswordInput.IsEnabled && !dialog.SaveConnection.IsEnabled && !dialog.Disconnect.IsEnabled, "pending login disables conflicting edits");
            dialog.Close(); delayed.SetResult(Reply()); await pending; delayed = null;
            Check(before.SequenceEqual(File.ReadAllBytes(Path.Combine(dataRoot, "gateway.json"))) && dialog.PasswordInput.Password.Length == 0, "closed dialog cancels late result and keeps password out of saved state");
            var legacy = Path.Combine(output, "legacy"); Directory.CreateDirectory(legacy);
            var token = "aurora_" + new string('b', 43); GatewaySettings.Save(legacy, GatewaySettings.Create("https://legacy.invalid/", token));
            var old = GatewaySettings.Load(legacy)!; Check(old.Token == token && old.Username is null, "legacy token profiles remain readable for migration");
            using (var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(legacy, "gateway.json"))))
            {
                File.WriteAllBytes(Path.Combine(legacy, "gateway-token.bin"), Convert.FromBase64String(json.RootElement.GetProperty("protected_token").GetString()!));
                File.WriteAllText(Path.Combine(legacy, "gateway.json"), "{\"endpoint\":\"https://legacy.invalid/\"}");
            }
            Check(GatewaySettings.Load(legacy)?.Token == token, "old separate DPAPI script credential stays compatible");
            var blocked = Path.Combine(output, "blocked"); File.WriteAllText(blocked, "fixture"); main.BindGatewayConnection(blocked, Create, Login, Logout);
            dialog = main.OpenGatewayConnection()!; dialog.UsernameInput.Text = "jacky"; dialog.PasswordInput.Password = password; await dialog.SaveAsync();
            Check(dialog.ConnectionStatus.Text.Contains("原连接保留") && (await main.RunRequestAsync("保存失败")).Plan?.Reply == "route-1", "storage failure never publishes the candidate planner");
            dialog.Close(); main.BindGatewayConnection(dataRoot, Create, Login, Logout); dialog = main.OpenGatewayConnection()!;
            logoutOffline = true; await dialog.DisconnectAsync(); logoutOffline = false;
            Check(GatewaySettings.Load(dataRoot)?.Token == secret && dialog.ConnectionStatus.Text.Contains("无法完成退出"), "failed server logout leaves local login configured");
            await dialog.DisconnectAsync();
            Check(logoutCalls == 2 && GatewaySettings.Load(dataRoot) is null && !dialog.Disconnect.IsEnabled, "logout revokes current session then clears local connection");
            Check((await main.RunRequestAsync("退出后")).Plan?.Reply == "default", "logout switches to unconfigured planner only after clear");
            dialog.Close(); File.WriteAllText(Path.Combine(dataRoot, "gateway.json"), "{invalid"); dialog = main.OpenGatewayConnection()!;
            Check(dialog.ConnectionStatus.Text.Contains("重新登录") && dialog.Disconnect.IsEnabled, "malformed connection remains repairable through account window");
            dialog.UsernameInput.Text = "jacky"; dialog.PasswordInput.Password = password; await dialog.SaveAsync();
            Check(GatewaySettings.Load(dataRoot)?.Username == "jacky", "fresh account login repairs malformed profile"); dialog.Close();
            var expired = GatewaySettings.Create("https://example.invalid/", secret, "jacky", DateTimeOffset.UtcNow.AddMinutes(-1)); GatewaySettings.Save(dataRoot, expired);
            dialog = main.OpenGatewayConnection()!; Check(dialog.ConnectionStatus.Text.Contains("已到期"), "expired saved account does not display a valid login claim"); dialog.Close();
            var busy = new BusyPlanner(); main.BindGatewayConnection(dataRoot, _ => busy, Login, Logout); main.ApplyGatewayConnection(null);
            var active = main.RunRequestAsync("等待"); await Render();
            Check(main.IsBusy && !main.TokenSettings.IsEnabled && main.OpenGatewayConnection() is null, "ongoing AI request disables account replacement");
            await main.RunRequestAsync("取消"); await active; await Task.Delay(100); await Render();
            Check(main.TokenSettings.IsEnabled, "account entry re-enables after cancellation");
            dialog = main.OpenGatewayConnection()!; dialog.PasswordInput.Password = password;
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "closed.json"), JsonSerializer.Serialize(new { dialog_closed = !dialog.IsVisible, password_cleared = dialog.PasswordInput.Password.Length == 0 }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "connection.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, real_password_used = false, real_model_called = false }, JsonData.Options));
            main.Close();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
    private sealed class RoutePlanner(string route) : IPlanner
    { public Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) => Task.FromResult(new ActionPlan(route, [])); }
    private sealed class BusyPlanner : IPlanner
    { public async Task<ActionPlan> PlanAsync(string request, DesktopState state, ScreenArea screen, CancellationToken cancellation) { await Task.Delay(Timeout.Infinite, cancellation); return new("unreachable", []); } }
}
