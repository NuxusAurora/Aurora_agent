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
    internal static async Task RunAsync(string output, MainWindow main)
    {
        Directory.CreateDirectory(output);
        try
        {
            void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            async Task Render(string? name = null)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (name is null) return;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(main.ActualWidth), (int)Math.Ceiling(main.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(main);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            void Toggle() => main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            int Rays() => main.ThinkingFeet.Children.OfType<UIElement>().Count(ray => ray.Visibility == Visibility.Visible);
            void UnclippedMark()
            {
                var clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(main.MarkToggle);
                Require(main.InputRow.ActualHeight >= main.AgentMark.ActualHeight && (clip is null || clip.Bounds.Contains(new Rect(main.MarkToggle.RenderSize))), "底部图标仍被输入行裁切。");
            }
            ScaleTransform[] scales = [main.CenterScale, main.TopFootScale, main.RightFootScale, main.LeftFootScale, main.UpperRightRayScale, main.BottomRayScale, main.UpperLeftRayScale];
            bool Clean() => main.MessageMotionClean && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0 && scales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1);
            var data = Path.Combine(output, "data");
            await Render("light-compact");
            UnclippedMark();
            Require(main.SelectedVariant == AgentVariant.Light && Rays() == 3 && main.Height == 44 && !main.VariantPicker.IsVisible, "默认图标或紧凑入口改变。");
            Toggle(); await Task.Delay(400); await Render("light-chat");
            Require(main.VariantPicker.IsVisible && main.LightVariant.IsChecked == true && main.ProVariant.IsChecked == false && main.HistoryEmpty.IsVisible, "空聊天里没有模式选择。");
            main.Request.Text = "保留我的草稿";
            main.ProVariant.IsChecked = true; await Render("pro-chat");
            UnclippedMark();
            Require(main.SelectedVariant == AgentVariant.Pro && Rays() == 6 && main.HistoryExpanded && main.Request.Text == "保留我的草稿" && main.ChatHistory.Count == 0 && AutomationProperties.GetName(main.AgentMark) == "Aurora-pro", "切换六角图标影响了草稿、记录或无障碍名称。");
            Require(new AgentVariantPreferences(data).Current == AgentVariant.Pro && File.ReadAllText(Path.Combine(data, "agent-variant.txt")) == "pro", "选择没有持久化或保存了供应商信息。");
            var native = DesktopLayer.Verify(main);
            Toggle(); await Task.Delay(400); await Render("pro-compact");
            UnclippedMark();
            Require(main.Height == 44 && main.SelectedVariant == AgentVariant.Pro && Rays() == 6 && Clean(), "收起聊天没有保留图标或过渡未清理。");
            Toggle(); await Task.Delay(400); await Render();
            main.Request.Clear();
            main.ShowExternalError("保留这条历史。"); await Render();
            main.LightVariant.IsChecked = true; await Render();
            Require(main.SelectedVariant == AgentVariant.Light && Rays() == 3 && main.ChatHistory.Single().Text == "保留这条历史。" && new AgentVariantPreferences(data).Current == AgentVariant.Light, "切回light丢失聊天或未保存。");
            main.ProVariant.IsChecked = true; await Render();
            var pending = main.RunRequestAsync("等待");
            await Task.Delay(300); await Render("pro-thinking");
            Require(main.IsThinking && !main.LightVariant.IsEnabled && !main.ProVariant.IsEnabled, "请求期间仍可改变模式。");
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
            // Corrupt/missing preferences and an unwritable destination preserve a safe choice.
            var storage = Path.Combine(output, "storage"); Directory.CreateDirectory(storage);
            File.WriteAllText(Path.Combine(storage, "agent-variant.txt"), "unrecognized");
            Require(new AgentVariantPreferences(storage).Current == AgentVariant.Light, "无效配置没有安全默认值。");
            var failingPath = Path.Combine(output, "not-a-directory"); File.WriteAllText(failingPath, "fixture");
            var failure = new AgentVariantPreferences(failingPath);
            try { failure.Select(AgentVariant.Pro); throw new InvalidOperationException("保存失败被接受。"); }
            catch (IOException) { Require(failure.Current == AgentVariant.Light, "保存失败改变了选择。"); }
            main.ProVariant.Focus(); await Render("pro-keyboard-focus");
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "variant-close.json"), JsonSerializer.Serialize(new { passed = Clean() && !main.IsBusy && main.ChatHistory.Count == 0, all_seven_scale_clocks_removed = Clean(), waited_for_request_cleanup = !main.IsBusy, history_cleared = main.ChatHistory.Count == 0 }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "variant.json"), JsonSerializer.Serialize(new
            {
                passed = true, three_and_six_rays = true, selection_survives_reload = true,
                selection_keeps_draft_and_history = true, compact_size_retained = true,
                selection_disabled_while_busy = true, all_seven_shapes_share_animation = true,
                cancellation_restores_controls = true, invalid_preferences_use_light = true,
                failed_save_preserves_choice = true, native, frames,
                bottom_mark_unclipped_in_compact_and_chat = true,
                backend = "existing Codex; DeepSeek connection deferred by user"
            }, JsonData.Options));
            var closingRequest = main.RunRequestAsync("等待");
            await Task.Delay(300);
            main.Close();
            Require(main.IsVisible, "请求途中关闭没有等待取消清理。");
            await closingRequest;
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
