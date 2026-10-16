using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Explicit isolated acceptance modes. Never used for normal requests.
internal static class NativeToolsProbe
{
    internal static void ShowFixture(string root)
    {
        Directory.CreateDirectory(root);
        var input = new TextBox { Text = "original", Margin = new Thickness(0, 12, 0, 12), Padding = new Thickness(8), MinHeight = 36 };
        // UIA owns this test field; physical typing must not contaminate its exact-value assertions.
        input.PreviewTextInput += (_, e) => e.Handled = true;
        input.PreviewKeyDown += (_, e) => e.Handled = true;
        AutomationProperties.SetAutomationId(input, "native-input"); AutomationProperties.SetName(input, "验收输入");
        var button = new Button { Content = "验收点击", MinHeight = 36 };
        AutomationProperties.SetAutomationId(button, "native-button");
        button.Click += (_, _) => File.WriteAllText(Path.Combine(root, "invoked.txt"), input.Text);
        var password = new PasswordBox { Password = "fixture-secret-never-return", Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(password, "native-password"); AutomationProperties.SetName(password, "验收密码");
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = "Aurora 原生工具验收", FontSize = 18 }); panel.Children.Add(input); panel.Children.Add(button); panel.Children.Add(password);
        var window = new Window { Title = "Aurora Native Tool Fixture", Width = 360, Height = 290, Left = 80, Top = 60, Content = panel, ShowInTaskbar = true };
        window.Loaded += (_, _) => File.WriteAllText(Path.Combine(root, "ready.txt"), new System.Windows.Interop.WindowInteropHelper(window).Handle.ToInt64().ToString());
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(90) }; expiry.Tick += (_, _) => window.Close();
        window.Closed += (_, _) => expiry.Stop(); expiry.Start(); Application.Current.MainWindow = window; window.Show();
    }
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); Process? fixture = null;
        void Check(bool valid, string name) { if (!valid) throw new InvalidOperationException(name); checks.Add(name); }
        try
        {
            var root = Path.Combine(output, "fixture"); Directory.CreateDirectory(root);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Aurora.exe")) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--native-tools-fixture"); start.ArgumentList.Add(root);
            fixture = Process.Start(start) ?? throw new InvalidOperationException("无法启动独立验收窗口。");
            await Until(() => File.Exists(Path.Combine(root, "ready.txt")));
            var handle = int.Parse(File.ReadAllText(Path.Combine(root, "ready.txt")));
            var dataRoot = Path.Combine(output, "data"); var workspace = Path.Combine(dataRoot, "agent-workspace");
            var desktop = new IsolatedDesktopTools(workspace);
            // Published clients need not be near a checkout. Explicit fixtures make
            // the protection assertion independent of zero/one/many discovered roots.
            var discoveredRoots = App.ToolProtectedRoots();
            var protectedFixtures = new[] { Path.Combine(output, "protected-one"), Path.Combine(output, "protected-two") };
            foreach (var folder in protectedFixtures) Directory.CreateDirectory(folder);
            var approvals = 0;
            using var runtime = new NativeToolRuntime(dataRoot, (_, _) => { Interlocked.Increment(ref approvals); return Task.FromResult(true); }, desktop,
                discoveredRoots.Concat(protectedFixtures));
            async Task<LocalToolResult> Call(string name, object values) => await runtime.ExecuteAsync("仅操作Aurora独立验收窗口", new(Guid.NewGuid().ToString("N"), name, JsonSerializer.Serialize(values)), default);
            var list = await Call("list_windows", new { });
            using (var json = JsonDocument.Parse(list.Output)) Check(list.Success && json.RootElement.GetProperty("windows").EnumerateArray().Any(window => window.GetProperty("window").GetInt32() == handle), "native list_windows finds actual independent fixture");
            async Task<JsonElement> Inspect()
            {
                var inspected = await Call("inspect_window", new { window = handle });
                Check(inspected.Success, "native UIA tree query succeeded");
                using var json = JsonDocument.Parse(inspected.Output); return json.RootElement.Clone();
            }
            var tree = await Inspect();
            var input = tree.GetProperty("elements").EnumerateArray().Single(element => element.GetProperty("automation_id").GetString() == "native-input");
            var password = tree.GetProperty("elements").EnumerateArray().Single(element => element.GetProperty("automation_id").GetString() == "native-password");
            Check(input.GetProperty("value").GetString() == "original" && input.GetProperty("set_value").GetBoolean(), "UIA reads actual textbox value and writable capability");
            Check(password.GetProperty("password").GetBoolean() && password.GetProperty("value").GetString() == "" && !password.GetProperty("set_value").GetBoolean(), "UIA hides password value and refuses password writes");
            Check((await Call("set_control_value", new { element = input.GetProperty("element").GetString(), value = "原生工具 verified" })).Success, "native value setter writes Chinese text and reads back");
            Check(!(await Call("set_control_value", new { element = input.GetProperty("element").GetString(), value = "repeat" })).Success, "consumed element identity is not replayed");
            tree = await Inspect();
            input = tree.GetProperty("elements").EnumerateArray().Single(element => element.GetProperty("automation_id").GetString() == "native-input");
            Check(input.GetProperty("value").GetString() == "原生工具 verified", "fresh UIA inspection verifies external textbox contents; actual=" + input.GetProperty("value").GetString());
            var button = tree.GetProperty("elements").EnumerateArray().Single(element => element.GetProperty("automation_id").GetString() == "native-button");
            Check((await Call("invoke_control", new { element = button.GetProperty("element").GetString() })).Success, "native Invoke calls exact observed button");
            await Until(() => File.Exists(Path.Combine(root, "invoked.txt")));
            Check(File.ReadAllText(Path.Combine(root, "invoked.txt")) == "原生工具 verified", "fixture records actual click effect");
            var capture = await Call("capture_window", new { window = handle });
            using (var json = JsonDocument.Parse(capture.Output))
            {
                var path = json.RootElement.GetProperty("path").GetString()!;
                Check(capture.Success && File.Exists(path) && new FileInfo(path).Length > 1000 && !json.RootElement.GetProperty("model_can_see_image").GetBoolean(), "native screenshot saves actual pixels with honest text-model capability");
                File.Copy(path, Path.Combine(output, "fixture-screen.png"));
            }
            Check(!(await Call("invoke_control", new { element = "fabricated" })).Success, "guessed control identity rejected");
            tree = await Inspect();
            var stale = tree.GetProperty("elements")[0].GetProperty("element").GetString();
            await using (await runtime.OpenRequestAsync(default)) { }
            Check(desktop.WorkerId is null && !(await Call("invoke_control", new { element = stale })).Success, "request end destroys worker and observed control identities");
            var ownWindow = new Window(); var ownHandle = new System.Windows.Interop.WindowInteropHelper(ownWindow).EnsureHandle();
            Check(!(await Call("inspect_window", new { window = ownHandle.ToInt32() })).Success, "own Aurora UI is unavailable to desktop model tools");
            ownWindow.Close();
            var hanging = new IsolatedDesktopTools(Path.Combine(output, "worker-timeout-fixture"), TimeSpan.FromMilliseconds(600));
            using (var empty = JsonDocument.Parse("{}"))
            {
                var timer = Stopwatch.StartNew();
                try { await hanging.ExecuteAsync("probe_hang", empty.RootElement, default); Check(false, "worker deadline"); }
                catch (TimeoutException) { Check(timer.Elapsed < TimeSpan.FromSeconds(5) && hanging.WorkerId is null && File.Exists(Path.Combine(output, "worker-timeout-fixture", "entered.txt")), "hung UIA worker deadline kills isolated process"); }
                using var cancelled = new CancellationTokenSource(300);
                try { await hanging.ExecuteAsync("probe_hang", empty.RootElement, cancelled.Token); Check(false, "worker cancellation"); }
                catch (OperationCanceledException) { Check(hanging.WorkerId is null, "desktop cancellation kills isolated worker with no late callback"); }
            }
            var operation = new ToolApproval("把验收文件写到桌面，并读回确认。", "run_shell", "实际路径：C:\\Users\\example\\Desktop\n\nPowerShell：\n[IO.File]::WriteAllText('验收.txt','Aurora')\nGet-Content -LiteralPath '验收.txt'\n\n超时上限：60秒");
            var launched = "";
            var browser = new IsolatedDesktopTools(workspace, launchUrl: url => { launched = url; return "launch fixture"; });
            using (var link = JsonDocument.Parse("{\"url\":\"https://example.com/\"}"))
                await browser.ExecuteAsync("open_url", link.RootElement, default);
            browser.Reset();
            Check(launched == "https://example.com/" && browser.WorkerId is null, "browser launch uses main adapter outside disposable UIA process tree");
            var dialog = new ToolApprovalWindow(operation, default); dialog.Show();
            await dialog.Dispatcher.InvokeAsync(dialog.UpdateLayout, DispatcherPriority.Render);
            Render(dialog, Path.Combine(output, "approval.png"));
            Check(dialog.OriginalRequest.Text == operation.UserRequest && dialog.Details.Text == operation.Details && !dialog.AllowButton.IsDefault, "approval shows exact request and full operation without default grant");
            Check(dialog.ActualHeight <= SystemParameters.WorkArea.Height && dialog.Details.ActualHeight > 40, "approval layout fits current DPI work area and scrolls long parameters");
            dialog.DenyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!await dialog.Result && dialog.Details.Text.Length == 0, "deny closes dialog and clears command content");
            dialog = new ToolApprovalWindow(operation, default); dialog.Show(); dialog.AllowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(await dialog.Result, "explicit allow grants only current dialog operation");
            dialog = new ToolApprovalWindow(operation, default); dialog.Show(); dialog.Close(); Check(!await dialog.Result, "window close defaults to denial");
            using (var cancellation = new CancellationTokenSource())
            {
                dialog = new ToolApprovalWindow(operation, cancellation.Token); dialog.Show(); cancellation.Cancel();
                try { await dialog.Result; Check(false, "cancelled approval"); }
                catch (OperationCanceledException) { Check(!dialog.IsVisible, "request cancellation closes confirmation and returns cancellation"); }
            }
            var assembly = typeof(App).Assembly;
            var control = Path.Combine(workspace, "allowed-write.txt");
            var approvalsBeforeWrite = approvals;
            Check((await Call("write_file", new { path = control, content = "allowed", overwrite = false })).Success
                && File.ReadAllText(control) == "allowed" && approvals == approvalsBeforeWrite, "workspace write succeeds without approval as protection positive control");
            for (var index = 0; index < protectedFixtures.Length; index++)
            {
                var forbidden = Path.Combine(protectedFixtures[index], "native-tools-must-not-write.txt");
                approvalsBeforeWrite = approvals;
                Check(!(await Call("write_file", new { path = forbidden, content = "blocked", overwrite = false })).Success
                    && !File.Exists(forbidden) && approvals == approvalsBeforeWrite, $"explicit protected root {index + 1} is rejected before approval and side effects");
            }
            Check(assembly.GetType("ClearDesk.Desktop.CodexPlanner") is null && assembly.GetType("ClearDesk.Desktop.CodexLocalTools") is null, "production assembly excludes both legacy Codex runtime types");
            var unavailable = new UnavailableGatewayPlanner("请配置Aurora网关");
            try { await unavailable.PlanAsync("创建文件", DesktopState.Initial, new(0, 0, 1600, 1000), default); Check(false, "offline"); }
            catch (InvalidOperationException error) { Check(error.Message.Contains("网关"), "unconfigured product reports gateway setup without CLI fallback"); }
            File.WriteAllText(Path.Combine(output, "native-desktop.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks, discovered_protected_roots = discoveredRoots.Length, fixture_protected_roots = protectedFixtures.Length, codex_called = false, provider_called = false }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
            File.WriteAllText(Path.Combine(output, "native-desktop-failed.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }, JsonData.Options));
            Application.Current.Shutdown(1);
        }
        finally
        {
            if (fixture is not null)
            {
                if (!fixture.HasExited) { fixture.CloseMainWindow(); if (!fixture.WaitForExit(2000)) fixture.Kill(true); }
                fixture.Dispose();
            }
        }
    }
    private static async Task Until(Func<bool> condition)
    {
        var time = Stopwatch.StartNew();
        while (!condition()) { if (time.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("验收状态未到达。"); await Task.Delay(100); }
    }
    private static void Render(Window window, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * 2), (int)Math.Ceiling(window.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path); encoder.Save(output);
    }
}
