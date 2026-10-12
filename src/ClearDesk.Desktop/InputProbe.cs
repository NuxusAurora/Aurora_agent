using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Only injected by the explicit --input-smoke entry point, never the normal app.
internal static class InputProbe
{
    internal sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            if (text == "等待") await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
            if (text == "连接失败") throw new InvalidOperationException("暂时无法连接，请稍后再试。");
            return text switch
            {
                "需要补充" => new("想把时钟放在哪一侧？", []),
                "无效操作" => new("", [new("set_clock_count", Count: 2)]),
                "退出验收" => new("", [new("quit")]),
                _ => new("已调整时钟，并保存了你的桌面布局。", [new("set_clock_count", Count: 1)])
            };
        }
    }

    internal static async Task RunAsync(string output, MainWindow main, DesktopController controller)
    {
        Directory.CreateDirectory(output);
        try
        {
            async Task Render(string? name = null)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
                if (name is null) return;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(main.ActualWidth), (int)Math.Ceiling(main.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(main); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
            void Stopped() => Require(!main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0 && main.AgentMark.Opacity == 1, "请求结束后标志仍在旋转或未恢复。");
            string[] VisibleText() => Descendants(main).OfType<TextBlock>().Where(text => text.IsVisible && !string.IsNullOrEmpty(text.Text)).Select(text => text.Text).ToArray();
            await Render("idle");
            var fixedCenter = main.CenterHexagon.TransformToAncestor(main.AgentMark).Transform(new Point(23, 16));
            Require(main.ThinkingFeet.Children.Count == 3 && main.CenterHexagon.Parent != main.ThinkingFeet, "六边形和三个角块没有独立图层。");
            Stopped();
            Require(main.Height <= 100 && Descendants(main).OfType<TextBox>().Count() == 1 && !Descendants(main).Any(item => item is Button or Slider or ComboBox), "入口不是单个紧凑输入框。");
            Require(VisibleText().Length == 0, "空闲入口仍有冗余文字。");
            var success = await main.RunRequestAsync("显示时钟");
            await Render("success");
            Stopped();
            Require(success.Report?.Success == true && controller.Snapshot.Widgets.Count(widget => widget.Kind == "clock") == 1 && VisibleText().Length == 0, "成功调整后仍有回执或执行未生效。");
            var clarification = await main.RunRequestAsync("需要补充");
            await Render("clarification");
            Stopped();
            Require(clarification.Plan is { Actions.Length: 0 } && VisibleText().SequenceEqual(["想把时钟放在哪一侧？"]), "澄清提示没有出现在输入框内。");
            main.Request.Text = "放到左边";
            await Render();
            Require(VisibleText().Length == 0 && main.Request.Text == "放到左边", "开始输入后澄清文字没有让位。");
            await main.RunRequestAsync("连接失败");
            await Render("error");
            Stopped();
            Require(VisibleText().SequenceEqual(["暂时无法连接，请稍后再试。"]), "失败提示被隐藏。");
            await main.RunRequestAsync("无效操作");
            await Render();
            Stopped();
            Require(VisibleText().Length == 1 && controller.Snapshot.Widgets.Count(widget => widget.Kind == "clock") == 1, "执行失败没有提示或未拒绝无效状态。");
            var pending = main.RunRequestAsync("等待");
            await Task.Delay(90);
            await Render("starting");
            var rampAngle = main.ThinkingRotation.Angle;
            Require(!SystemParameters.ClientAreaAnimation || rampAngle is > 0 and < 18, "起转没有经过缓入阶段。");
            await Task.Delay(180);
            await Render();
            Require(VisibleText().Length == 0 && main.IsThinking && (!SystemParameters.ClientAreaAnimation || main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle > 0), "处理时标志没有旋转或仍有冗余状态文字。");
            await Render("thinking");
            var thinkingAngle = main.ThinkingRotation.Angle;
            var frames = new List<object>();
            for (var frame = 0; frame < 65; frame++)
            {
                await Render("frame-" + frame.ToString("D3"));
                Require(main.CenterHexagon.TransformToAncestor(main.AgentMark).Transform(new Point(23, 16)) == fixedCenter && main.CenterHexagon.RenderTransform.Value.IsIdentity, "中央六边形跟随角块旋转。");
                frames.Add(new { frame, elapsed = frame * 35, angle = main.ThinkingRotation.Angle });
                await Task.Delay(35);
            }
            Require(!SystemParameters.ClientAreaAnimation || main.ThinkingRotation.Angle != thinkingAngle, "思考标志没有持续旋转。");
            var angleBeforeCancel = main.ThinkingRotation.Angle;
            await main.RunRequestAsync("取消");
            await Render(); // Let the cancelled planner continuation enter its finally block.
            var stopDifference = Math.Abs(main.ThinkingRotation.Angle - angleBeforeCancel) % 360;
            Require(!main.IsThinking && (!SystemParameters.ClientAreaAnimation || Math.Min(stopDifference, 360 - stopDifference) < 10), "结束时仍思考或发生突然角度跳变。");
            await Task.Delay(70);
            await Render("settling");
            Require(!SystemParameters.ClientAreaAnimation || main.ThinkingRotation.HasAnimatedProperties, "结束回正没有过渡动画。");
            await pending;
            await Render();
            Require(VisibleText().Length == 0 && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0, "取消后标志没有停止或入口没有恢复简洁状态。");
            Stopped();
            await main.RunRequestAsync("显示时钟");
            await Render();
            Require(VisibleText().Length == 0, "再次成功后仍有旧提示。");
            Stopped();
            File.WriteAllText(Path.Combine(output, "input-smoke.json"), JsonSerializer.Serialize(new { passed = true, single_input = true, idle_and_success_no_text = true, clarification_inside_input = true, typing_hides_feedback = true, planner_and_execution_errors_visible = true, cancellation_cleans_feedback = true, fixed_hexagon = true, three_rotating_feet = true, thinking_rotation = SystemParameters.ClientAreaAnimation, ramp_angle = rampAngle, thinking_angle = thinkingAngle, steady_rotation_seconds = 1.8, exit_transition_ms = 240, stop_has_no_angle_jump = true, stopped_after_success_clarification_errors_cancel = true, width = main.ActualWidth, height = main.ActualHeight, main_native = DesktopLayer.Verify(main), frames }, JsonData.Options));
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "quit-motion.json"), JsonSerializer.Serialize(new { passed = !main.IsBusy && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0, shutdown_cleans_request_and_animation = true }, JsonData.Options));
            await main.RunRequestAsync("退出验收");
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
}
