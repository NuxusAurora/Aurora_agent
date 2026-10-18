using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class ToolApprovalProbe
{
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    private static bool Above(Window higher, Window lower)
    {
        var expected = new WindowInteropHelper(higher).Handle;
        var current = GetWindow(new WindowInteropHelper(lower).Handle, 3);
        for (var count = 0; current != IntPtr.Zero && count < 1000; count++, current = GetWindow(current, 3))
            if (current == expected) return true;
        return false;
    }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
            => throw new InvalidOperationException("Approval probe does not change the desktop.");
    }
    private sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); return new("", []); }
    }
    internal static async Task RunAsync(string output)
    {
        // This mouse/keyboard probe does not test tablets. Hardware enumeration
        // can block WPF's capture release while the isolated process shuts down.
        AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true);
        Directory.CreateDirectory(output); var checks = new List<string>();
        void Trace(string stage) => File.AppendAllText(Path.Combine(output, "lifecycle.log"), stage + "\n");
        Application.Current.Exit += (_, _) => Trace("application-exit");
        MainWindow? main = null; WidgetHost? host = null; ToolApprovalWindow? dialog = null;
        void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks.Add(message); }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout();
            BitmapSource bitmap;
            if (element == main?.ChatSurface) bitmap = main.CapturePanel();
            else
            {
                var render = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * 2), (int)Math.Ceiling(element.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                render.Render(element); bitmap = render;
            }
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        try
        {
            var screen = new ScreenArea(0, 0, 1280, 800); host = new(new TestMusicViewSource(), new DesktopLayer());
            main = new(new DesktopController(new DesktopState(1, 0, []), screen, new StateStore(Path.Combine(output, "data"), screen), host, new External()), host, new Planner(), screen, "");
            Application.Current.MainWindow = main;
            var notices = 0;
            var policy = new ToolApprovalPolicy((operation, token) => { token.ThrowIfCancellationRequested(); notices++; main.ShowToolRisk(operation.Tool + " · " + operation.Risk); return Task.CompletedTask; });
            main.BindToolApproval(policy); main.BindProWindowSize(new(Path.Combine(output, "data"), "pro-chat")); main.Show(); main.Request.Text = "保留草稿";
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Check(main.OneClickApproval.IsEnabled && !policy.Enabled && main.OneClickApproval.Content.ToString() == "逐次确认", "composer initially shows manual permission mode");
            main.OneClickApproval.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.MoreFunctionsMenu.IsOpen = false;
            Check(main.ToolPermissionsMenu.IsOpen && !policy.Enabled, "opening the permission menu grants no permissions");
            main.AutomaticPermission.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Check(policy.Enabled && main.ChatHistory.Any(message => message.Text.Contains("上传私人数据")) && main.Request.Text == "保留草稿", "one click enables and records risks without clearing input");
            await Task.Delay(350); Capture(main.ChatSurface, "enabled-risk");
            main.ProVariant.IsChecked = true; await Task.Delay(400);
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Check(main.OneClickApproval.IsVisible && main.Composer.IsAncestorOf(main.OneClickApproval), "Pro approval is inside composer");
            var approvalBounds = main.OneClickApproval.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.OneClickApproval.RenderSize));
            Check(approvalBounds.Left >= 0 && approvalBounds.Right <= main.Composer.ActualWidth && approvalBounds.Bottom <= main.Composer.ActualHeight,
                "Pro approval fits composer without clipping");
            Capture(main.ChatSurface, "pro-composer");
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Capture((FrameworkElement)VisualTreeHelper.GetChild(main.MoreFunctionsMenu, 0), "enabled-menu"); main.MoreFunctionsMenu.IsOpen = false;
            using var runtime = new NativeToolRuntime(Path.Combine(output, "tools"), (_, _) => Task.FromResult(false), approvalPolicy: policy);
            var external = Path.Combine(output, "external.txt"); File.WriteAllText(external, "original");
            var result = await runtime.ExecuteAsync("读取验收文件", new("read", "read_file", JsonSerializer.Serialize(new { path = external })), default);
            Check(result.Success && notices == 1 && main.ChatHistory.Last().Text.Contains("私人数据"), "automatic tool shows nonblocking risk in chat");
            File.WriteAllText(Path.Combine(runtime.Workspace, "read-only.ps1"), "format diskpart node.exe");
            var shell = await runtime.ExecuteAsync("读取脚本文件与格式化输出", new("shell", "run_shell",
                JsonSerializer.Serialize(new { script = "Get-Content './read-only.ps1'; Get-Item . | Format-Wide Name", working_directory = "." })), default);
            Check(shell.Success && notices == 2, "packaged embedded shell parser treats file contents and output formatting as ordinary operations");
            ToolApproval? unassessed = null;
            using var scriptRuntime = new NativeToolRuntime(Path.Combine(output, "script-tools"),
                (approval, _) => { unassessed = approval; return Task.FromResult(false); }, approvalPolicy: policy);
            var scriptResult = await scriptRuntime.ExecuteAsync("检查 SVG 渲染", new("script", "run_shell",
                JsonSerializer.Serialize(new { script = "node render-check.js", working_directory = "." })), default);
            Check(!scriptResult.Success && scriptResult.FailureKind == "denied" &&
                unassessed is { RiskLevel: ToolRiskLevel.Unassessed } && unassessed.Details.Contains("node render-check.js"),
                "packaged script execution remains manual and carries unassessed classification");
            main.Topmost = true;
            dialog = new(unassessed!, default); dialog.Show(); await dialog.Dispatcher.InvokeAsync(dialog.UpdateLayout, DispatcherPriority.Render);
            Check(ReferenceEquals(dialog.Owner, main), "pending confirmation stays owned by the main window instead of disappearing behind it");
            Check(dialog.Topmost && GetWindow(new WindowInteropHelper(dialog).Handle, 4) == new WindowInteropHelper(main).Handle,
                "confirmation retains the native owner and topmost level of a pinned main window");
            Check(dialog.ScopeNote.Text.StartsWith("需要确认：") && !dialog.ScopeNote.Text.Contains("重大风险") &&
                dialog.ScopeNote.Text.Contains("仅允许这一次") && dialog.DenyButton.IsKeyboardFocused,
                "unassessed script confirmation names uncertainty and defaults to denial");
            main.Activate(); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Check(Above(dialog, main), "reactivating the main window cannot cover a pending confirmation");
            main.Topmost = false; await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Check(!dialog.Topmost && Above(dialog, main), "confirmation follows unpinning while remaining above its owner");
            Capture(dialog, "script-confirmation");
            dialog.Close(); main.Topmost = false; Check(!await dialog.Result, "closing unassessed confirmation grants no permission");
            using (var scriptCancel = new CancellationTokenSource())
            {
                dialog = new(unassessed!, scriptCancel.Token); dialog.Show(); scriptCancel.Cancel();
                try { await dialog.Result; Check(false, "script cancellation expected"); }
                catch (OperationCanceledException) { Check(!dialog.IsVisible, "cancellation closes unassessed confirmation"); }
            }
            var pendingShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var pendingTools = new NativeToolRuntime(Path.Combine(output, "pending-tools"), async (operation, token) =>
            {
                dialog = new(operation, token); dialog.Show(); pendingShown.TrySetResult(); return await dialog.Result;
            }, approvalPolicy: policy))
            {
                var pendingScript = pendingTools.ExecuteAsync("检查预览脚本", new("pending-script", "run_shell", JsonSerializer.Serialize(new
                    { script = "& ('Write-'+'Output') 'full-access-preview'", working_directory = "." })), default);
                await pendingShown.Task.WaitAsync(TimeSpan.FromSeconds(5));
                main.OneClickApproval.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                main.FullAccessPermission.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(policy.Mode == ToolPermissionMode.FullAccess && main.OneClickApproval.Content.ToString() == "完全访问" && main.FullAccessPermission.IsChecked,
                    "full access is selected explicitly and displayed in the composer");
                Check(main.ChatHistory.Any(message => message.Text.Contains("完全访问已开启")), "full-access scope is recorded before automatic approval");
                var resumed = await pendingScript.WaitAsync(TimeSpan.FromSeconds(10));
                Check(resumed.Success && resumed.Output.Contains("full-access-preview") && !dialog!.IsVisible,
                    "full-access selection closes a pending native dialog and resumes the actual command");
            }
            main.OneClickApproval.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
            Capture((FrameworkElement)VisualTreeHelper.GetChild(main.ToolPermissionsMenu, 0), "full-access-menu");
            Check(main.ToolPermissionsMenu.Items.OfType<MenuItem>().Count(item => item.IsChecked) == 1, "permission menu marks exactly the active mode");
            main.ToolPermissionsMenu.IsOpen = false;
            Capture(main.ChatSurface, "full-access-composer");
            main.LightVariant.IsChecked = true; await Task.Delay(400);
            if (!main.OneClickApproval.IsVisible) { main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400); }
            var lightBounds = main.OneClickApproval.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.OneClickApproval.RenderSize));
            Check(main.OneClickApproval.IsVisible && policy.Mode == ToolPermissionMode.FullAccess && lightBounds.Left >= 0 && lightBounds.Right <= main.Composer.ActualWidth,
                "Light retains the selected full-access mode without clipping its compact control");
            Capture(main.ChatSurface, "full-access-light");
            main.ProVariant.IsChecked = true; await Task.Delay(400);
            var active = main.RunRequestAsync("等待"); await Task.Delay(80);
            main.OneClickApproval.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.ManualPermission.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(!policy.Enabled && main.OneClickApproval.Content.ToString() == "逐次确认", "full access can be disabled during an active request");
            main.OneClickApproval.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.FullAccessPermission.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(policy.Mode == ToolPermissionMode.FullAccess, "full access can be selected again before the owner closes");
            main.Close(); await active;
            Check(!policy.Enabled && policy.Mode == ToolPermissionMode.Manual, "closing owner resets all elevated approval modes");
            var operation = new ToolApproval("测试严重风险", "run_shell", "Format-Volume -DriveLetter Z", "可能破坏磁盘并造成数据丢失。");
            dialog = new(operation, default); dialog.Show(); await dialog.Dispatcher.InvokeAsync(dialog.UpdateLayout, DispatcherPriority.Render);
            Check(dialog.ScopeNote.Text.Contains("重大风险") && dialog.ScopeNote.Text.Contains("仅允许这一次"), "severe confirmation names risk and grants only once"); Capture(dialog, "severe-confirmation");
            dialog.DenyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check(!await dialog.Result, "severe denial grants no permission");
            dialog = new(operation, default); dialog.Show(); dialog.AllowButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Check(await dialog.Result, "explicit severe approval returns one decision");
            using var cancel = new CancellationTokenSource(); dialog = new(operation, cancel.Token); dialog.Show(); cancel.Cancel();
            try { await dialog.Result; Check(false, "cancellation expected"); } catch (OperationCanceledException) { Check(!dialog.IsVisible, "cancellation closes severe confirmation"); }
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally
        {
            Trace("close-dialog"); dialog?.Close();
            Trace("close-main"); main?.Close();
            Trace("dispose-host"); host?.Dispose();
            Trace("shutdown"); Application.Current.Shutdown(File.Exists(Path.Combine(output, "error.txt")) ? 1 : 0);
            Trace("shutdown-returned");
        }
    }
}
