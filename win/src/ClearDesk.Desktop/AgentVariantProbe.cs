using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit test entry only; exercises real controls with the existing bounded test planner.
internal static class AgentVariantProbe
{
    internal static async Task RunAsync(string output, MainWindow main, bool alignmentOnly = false)
    {
        Directory.CreateDirectory(output);
        try
        {
            using var tray = new TrayIconHost(main, () => main.Close());
            main.PreviewTextInput += (_, e) => e.Handled = true;
            main.PreviewKeyDown += (_, e) => e.Handled = true;
            void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            async Task Render(string? name = null)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                for (var attempt = 0; !main.IsBusy && main.ThinkingRotation.HasAnimatedProperties && attempt < 100; attempt++) await Task.Delay(16);
                if (name is null) return;
                var bitmap = main.CapturePanel();
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            void Toggle() => main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            if (alignmentOnly)
            {
                async Task Check(string name)
                {
                    await Render(name);
                    var bounds = main.ThinkingFeet.TransformToAncestor(main.ComposerGrid)
                        .TransformBounds(new Rect(3.0096, 1, 25.9808, 22.5));
                    var rowCenter = main.ComposerGrid.RowDefinitions[0].ActualHeight / 2;
                    Require(Math.Abs(bounds.Top + bounds.Height / 2 - rowCenter) < 0.1, "Light 三角标志未垂直居中。");
                    Require(main.MarkToggle.VerticalAlignment == VerticalAlignment.Center, "Light 按钮未居中。");
                }
                await Check("light-compact");
                Toggle(); await Task.Delay(400); await Check("light-expanded");
                main.SelectAgentVariant(AgentVariant.Pro, false); await Render();
                Require(main.MarkAlignment.Y == 0, "Pro 标志产生偏移。");
                main.SelectAgentVariant(AgentVariant.Light, false); await Check("light-return");
                File.WriteAllText(Path.Combine(output, "summary.json"), "{\"light_mark_centered\":true,\"mode_return_centered\":true,\"pro_offset_zero\":true}");
                main.Close(); Application.Current.Shutdown(0); return;
            }
            int Rays() => main.ThinkingFeet.Children.OfType<UIElement>().Count(ray => ray.Visibility == Visibility.Visible);
            void UnclippedMark()
            {
                var clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(main.MarkToggle);
                Require(main.InputRow.ActualHeight >= main.AgentMark.ActualHeight && (clip is null || clip.Bounds.Contains(new Rect(main.MarkToggle.RenderSize))), "底部图标仍被输入行裁切。");
            }
            ScaleTransform[] scales = [main.CenterScale, main.TopFootScale, main.RightFootScale, main.LeftFootScale, main.UpperRightRayScale, main.BottomRayScale, main.UpperLeftRayScale];
            bool Clean() => main.VariantMotionClean && main.MessageMotionClean && !main.ProClickRotation.HasAnimatedProperties && main.ProClickRotation.Angle == 0
                && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0 && scales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1);
            async Task SettleVariant()
            {
                for (var attempt = 0; main.IsVariantTransitioning && attempt < 70; attempt++) await Task.Delay(20);
                await Render();
                Require(main.VariantMotionClean, "切换动画结束后有残留时钟。");
            }
            var transitions = new List<object>();
            async Task CaptureTransition(string name, bool pro)
            {
                var samples = new List<(double Angle, double Growth)>();
                var captures = new List<(string Name, BitmapSource Bitmap)>();
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                if (SystemParameters.ClientAreaAnimation)
                {
                    // PNG encoding can take longer than the 300 ms spin-only
                    // phase on a busy desktop. Sample that phase before capture.
                    await Task.Delay(120);
                    await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
                    var earlyGrowth = main.UpperRightRay.Opacity;
                    samples.Add((main.VariantRotation.Angle, earlyGrowth));
                    transitions.Add(new { name, frame = -1, elapsed_ms = elapsed.Elapsed.TotalMilliseconds, angle = main.VariantRotation.Angle,
                        growth = earlyGrowth, bottom = main.BottomRay.Opacity, left = main.UpperLeftRay.Opacity, active = main.IsVariantTransitioning });
                }
                for (var frame = 0; frame < 36; frame++)
                {
                    await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
                    var growth = main.UpperRightRay.Opacity;
                    samples.Add((main.VariantRotation.Angle, growth));
                    var matrix = main.CenterHexagon.RenderTransform.Value;
                    Require(matrix.M12 == 0 && matrix.M21 == 0, "切换时中心六边形被旋转。");
                    Require(Math.Abs(main.UpperRightVariantScale.ScaleX - growth) < 0.00001 && Math.Abs(main.UpperRightVariantScale.ScaleY - growth) < 0.00001, "角块淡入与生长不同步。");
                    transitions.Add(new { name, frame, elapsed_ms = elapsed.Elapsed.TotalMilliseconds, angle = main.VariantRotation.Angle, growth, bottom = main.BottomRay.Opacity, left = main.UpperLeftRay.Opacity, active = main.IsVariantTransitioning });
                    if (frame is 0 or 12 or 24 or 35)
                    {
                        var bitmap = main.CapturePanel(); bitmap.Freeze();
                        captures.Add((name + "-" + frame.ToString("D2"), bitmap));
                    }
                    await Task.Delay(25);
                }
                foreach (var capture in captures)
                {
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(capture.Bitmap));
                    using var stream = File.Create(Path.Combine(output, capture.Name + ".png")); encoder.Save(stream);
                }
                if (SystemParameters.ClientAreaAnimation)
                {
                    Require(samples.Any(sample => Math.Abs(sample.Angle) > 1 && (pro ? sample.Growth < 0.001 : sample.Growth > 0.999)), "没有先旋转再改变角块。");
                    Require(samples.Any(sample => sample.Growth is > 0.05 and < 0.95), "新增角块没有渐变生长。");
                    Require(samples.Any(sample => pro ? sample.Angle > 180 : sample.Angle < -180), "切换旋转方向或完整过渡不正确。");
                }
                await SettleVariant();
            }
            var data = Path.Combine(output, "data");
            await Render("light-compact");
            UnclippedMark();
            Require(main.SelectedVariant == AgentVariant.Light && Rays() == 3 && main.PresentedHeight == 52 && main.InputRow.ActualHeight == 36 && !main.VariantPicker.IsVisible, "默认图标、52高紧凑入口或36高输入行改变。");
            Toggle(); await Task.Delay(400); await Render("light-chat");
            Require(main.VariantPicker.IsVisible && main.LightVariant.IsChecked == true && main.ProVariant.IsChecked == false && main.HistoryEmpty.IsVisible, "空聊天里没有模式选择。");
            main.Request.Text = "保留我的草稿";
            main.ProVariant.IsChecked = true;
            await CaptureTransition("light-to-pro", true); await Render("pro-chat");
            UnclippedMark();
            Require(main.SelectedVariant == AgentVariant.Pro && Rays() == 6 && main.HistoryExpanded && main.Request.Text == "保留我的草稿" && main.ChatHistory.Count == 0 && AutomationProperties.GetName(main.AgentMark) == "Aurora-pro", "切换六角图标影响了草稿、记录或无障碍名称。");
            Require(new AgentVariantPreferences(data).Current == AgentVariant.Pro && File.ReadAllText(Path.Combine(data, "agent-variant.txt")) == "pro", "选择没有持久化或保存了供应商信息。");
            var native = new { pro_standalone = DesktopLayer.VerifyStandalone(main) };
            Require(native.pro_standalone, "Pro 没有切换为独立原生窗口。");
            var proWindowState = main.WindowState;
            Toggle(); await Task.Delay(100);
            Require(main.WindowState == proWindowState && main.IsVisible && main.HistoryExpanded && main.SelectedVariant == AgentVariant.Pro && Rays() == 6
                && (!SystemParameters.ClientAreaAnimation || main.ProClickRotation.HasAnimatedProperties && main.ProClickRotation.Angle > 0), "Pro 标志未旋转或改变了窗口/聊天状态。");
            for (var attempt = 0; main.ProClickRotation.HasAnimatedProperties && attempt < 60; attempt++) await Task.Delay(20);
            await Render();
            Require(Clean(), "Pro 点击旋转结束后遗留时钟或角度。");
            SystemCommands.MinimizeWindow(main);
            for (var attempt = 0; main.WindowState != WindowState.Minimized && attempt < 40; attempt++) await Task.Delay(25);
            Require(main.WindowState == WindowState.Minimized && main.SelectedVariant == AgentVariant.Pro && Rays() == 6 && Clean()
                && main.Request.Text == "保留我的草稿" && main.HistoryExpanded, "Pro 原生最小化改变了模式、草稿或动画状态。");
            main.WindowState = proWindowState; await Task.Delay(100); await Render("pro-restored");
            Require(main.WindowState == proWindowState && main.IsVisible && main.Request.Text == "保留我的草稿" && main.HistoryExpanded,
                "Pro 原生最小化后未还原窗口、草稿或聊天状态。");
            UnclippedMark();
            main.Request.Clear();
            main.ShowExternalError("保留这条历史。"); await Render();
            main.LightVariant.IsChecked = true; await CaptureTransition("pro-to-light", false);
            Require(main.SelectedVariant == AgentVariant.Light && Rays() == 3 && main.ChatHistory.Single().Text == "保留这条历史。" && new AgentVariantPreferences(data).Current == AgentVariant.Light, "切回light丢失聊天或未保存。");
            // Rapid reversal preserves the current angle/growth, then the newest target wins.
            main.ProVariant.IsChecked = true; await Task.Delay(340); await Render();
            var interruptedAngle = main.VariantRotation.Angle;
            var interruptedGrowth = main.UpperRightRay.Opacity;
            main.LightVariant.IsChecked = true; await Render();
            if (SystemParameters.ClientAreaAnimation)
                Require(Math.Abs(main.VariantRotation.Angle - interruptedAngle) < 25 && Math.Abs(main.UpperRightRay.Opacity - interruptedGrowth) < 0.1, "快速反向切换跳回了初始形态。");
            await Task.Delay(100); main.ProVariant.IsChecked = true;
            await SettleVariant();
            Require(main.SelectedVariant == AgentVariant.Pro && Rays() == 6, "旧切换回调覆盖了最后的模式。");
            // Exercise the same production boundary with motion disabled, without changing Windows settings.
            main.SelectAgentVariant(AgentVariant.Light, false); await Render();
            Require(Rays() == 3 && main.VariantMotionClean, "减少动画没有立即采用最终形态。");
            main.Request.Text = string.Concat(Enumerable.Repeat("很长的草稿。", 14));
            main.ProVariant.IsChecked = true; await Task.Delay(250);
            var switchingWindowState = main.WindowState;
            Toggle(); await Task.Delay(100); await Render();
            Require(main.WindowState == switchingWindowState && main.IsVisible && main.HistoryExpanded && !main.MessageRotation.HasAnimatedProperties
                && !main.ProClickRotation.HasAnimatedProperties && main.ProClickRotation.Angle == 0, "切换途中点击标志改变窗口或抢占了模式切换。");
            if (SystemParameters.ClientAreaAnimation) Require(main.IsVariantTransitioning, "开合聊天提前中断了模式切换。");
            UnclippedMark();
            main.WindowState = WindowState.Normal; await SettleVariant(); main.Request.Clear();
            main.SelectAgentVariant(AgentVariant.Light, false);
            main.ProVariant.IsChecked = true; await Task.Delay(250); await Render();
            if (SystemParameters.ClientAreaAnimation) Require(main.IsVariantTransitioning, "请求中断测试没有活动切换动画。");
            var pending = main.RunRequestAsync("等待");
            await Task.Delay(300); await Render("pro-thinking");
            Require(main.IsThinking && main.VariantMotionClean && !main.LightVariant.IsEnabled && !main.ProVariant.IsEnabled, "思考没有优先清理切换，或请求期间仍可改变模式。");
            // A programmatic check cannot bypass the busy guard either.
            main.LightVariant.IsChecked = true; await Render();
            Require(main.SelectedVariant == AgentVariant.Pro && main.ProVariant.IsChecked == true && Rays() == 6, "忙碌状态被绕过。");
            var frames = new List<object>();
            for (var frame = 0; frame < 30; frame++)
            {
                await Render(frame is 0 or 15 or 29 ? "pro-frame-" + frame : null);
                Require(scales.All(scale => Math.Abs(scale.ScaleX - main.CenterScale.ScaleX) < 0.00001 && Math.Abs(scale.ScaleY - main.CenterScale.ScaleY) < 0.00001), "七个图形的缩放不同步。");
                var matrix = main.CenterHexagon.RenderTransform.Value;
                Require(matrix.M12 == 0 && matrix.M21 == 0, "太阳图标中心随角块旋转。");
                frames.Add(new { frame, angle = main.ThinkingRotation.Angle, scale = main.CenterScale.ScaleX });
                await Task.Delay(45);
            }
            await main.RunRequestAsync("取消"); await pending; await Render("pro-cancelled");
            Require(!main.IsBusy && main.LightVariant.IsEnabled && main.ProVariant.IsEnabled && Clean(), "取消后切换未恢复或遗留新角块动画。");
            var exitPending = main.RunRequestAsync("等待"); await Task.Delay(250);
            SystemCommands.CloseWindow(main);
            await Task.Delay(150);
            Require(!main.IsVisible && tray.IsVisible && main.SelectedVariant == AgentVariant.Pro && main.IsBusy && !exitPending.IsCompleted,
                "Pro 忙碌时点击×没有隐藏到托盘，或错误取消了后台请求。");
            tray.ShowWindow(); await Task.Delay(100);
            Require(main.IsVisible && main.IsBusy && main.SelectedVariant == AgentVariant.Pro,
                "托盘没有恢复仍在执行的同一Pro窗口。");
            await main.RunRequestAsync("取消"); await exitPending; await SettleVariant();
            Require(!main.IsBusy && main.SelectedVariant == AgentVariant.Pro && main.VariantMotionClean,
                "托盘恢复后不能显式取消后台请求。");
            main.LightVariant.IsChecked = true;
            Require(main.WindowStyle == WindowStyle.None && !main.IsVariantSizeTransitioning, "返回 Light 仍有窗口变形动画。");
            main.ProVariant.IsChecked = true;
            await SettleVariant();
            Require(main.WindowStyle == WindowStyle.SingleBorderWindow && DesktopLayer.VerifyStandalone(main) && !main.IsVariantSizeTransitioning,
                "快速反向后没有恢复标准 Windows Pro 窗口。");
            // Corrupt/missing preferences and an unwritable destination preserve a safe choice.
            var storage = Path.Combine(output, "storage"); Directory.CreateDirectory(storage);
            File.WriteAllText(Path.Combine(storage, "agent-variant.txt"), "unrecognized");
            Require(new AgentVariantPreferences(storage).Current == AgentVariant.Light, "无效配置没有安全默认值。");
            var failingPath = Path.Combine(output, "not-a-directory"); File.WriteAllText(failingPath, "fixture");
            var failure = new AgentVariantPreferences(failingPath);
            try { failure.Select(AgentVariant.Pro); throw new InvalidOperationException("保存失败被接受。"); }
            catch (IOException) { Require(failure.Current == AgentVariant.Light, "保存失败改变了选择。"); }
            main.ProVariant.Focus(); await Render("pro-keyboard-focus");
            var switchActiveBeforeClose = false;
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "variant-close.json"), JsonSerializer.Serialize(new { passed = Clean() && !main.IsBusy && main.ChatHistory.Count == 0, switch_active_before_close = switchActiveBeforeClose, variant_clocks_removed = main.VariantMotionClean, all_seven_scale_clocks_removed = Clean(), history_cleared = main.ChatHistory.Count == 0 }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "variant.json"), JsonSerializer.Serialize(new
            {
                passed = true, three_and_six_rays = true, selection_survives_reload = true,
                selection_keeps_draft_and_history = true, compact_size_retained = true,
                selection_disabled_while_busy = true, all_seven_shapes_share_animation = true,
                cancellation_restores_controls = true, invalid_preferences_use_light = true,
                failed_save_preserves_choice = true, native, frames, transitions,
                spin_before_ray_growth = true, reverse_shrinks_rays = true,
                rapid_reversal_keeps_displayed_values = true, reduced_motion_finishes_immediately = true,
                request_interrupts_switch = true,
                chat_toggle_preserves_switch_and_fixed_center = true,
                compact_height = 52, input_row_height = 36,
                pro_mark_rotates_without_minimizing = true, pro_click_clock_removed = true,
                native_minimize_preserves_mode_draft_and_history = true,
                bottom_mark_unclipped_in_compact_and_chat = true,
                backend = "synthetic planner; production uses configured Aurora gateway"
            }, JsonData.Options));
            main.LightVariant.IsChecked = true; await Task.Delay(100);
            switchActiveBeforeClose = main.IsVariantTransitioning;
            if (SystemParameters.ClientAreaAnimation) Require(main.IsVariantTransitioning, "关闭测试没有活动切换时钟。");
            main.Close();
            Require(!main.IsVisible && Clean(), "切换途中关闭没有清理图标动画。");
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
