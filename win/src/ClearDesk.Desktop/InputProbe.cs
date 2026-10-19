using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit input/message acceptance only, never the normal app.
internal static class InputProbe
{
    // A repeating clock can return to the same angle after multiple full turns.
    // Integrate adjacent samples, retaining direction across the 360-degree wrap.
    internal static double RotationTravel(IReadOnlyList<double> angles)
    {
        var travel = 0.0;
        for (var index = 1; index < angles.Count; index++)
        {
            var delta = angles[index] - angles[index - 1];
            if (delta < -180) delta += 360;
            else if (delta > 180) delta -= 360;
            travel += delta;
        }
        return travel;
    }

    internal sealed class Planner : IPlanner
    {
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            if (text == "等待") await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
            if (text == "连接失败") throw new InvalidOperationException("暂时无法连接，请稍后再试。");
            return text switch
            {
                "需要补充" => new("想把时钟放在哪一侧？", []),
                "需要选项" => new("想把时钟放在哪一侧？\n1. 左侧\n2. 右侧", []),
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
                if (name?.StartsWith("reply-", StringComparison.Ordinal) == true) await Task.Delay(350);
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (name is null) return;
                var bitmap = main.CapturePanel(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
            }
            void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
            Require(RotationTravel([0, 90, 180, 270, 0, 90, 180, 270, 0]) == 720
                && RotationTravel([30, 30, 30]) == 0
                && RotationTravel([0, 270, 180, 90, 0, 270, 180, 90, 0]) == -720,
                "整圈同角度、停转或反转的动画采样判定错误。");
            ScaleTransform[] scales = [main.TopFootScale, main.RightFootScale, main.LeftFootScale, main.CenterScale];
            void Stopped() => Require(!main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0 && main.AgentMark.Opacity == 1 && scales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1), "请求结束后标志仍在旋转、缩放或未恢复。");
            string[] VisibleText() => Descendants(main).OfType<TextBlock>().Where(text => text.IsVisible && !string.IsNullOrEmpty(text.Text)).Select(text => text.Text).ToArray();
            await Render("idle");
            Point Center() => main.CenterHexagon.TransformToAncestor(main.AgentMark).Transform(new Point(16, 16));
            double Clearance()
            {
                var center = Center();
                var innerFoot = main.TopFoot.TransformToAncestor(main.AgentMark).Transform(new Point(16, 8.5));
                var hexEdge = main.CenterHexagon.TransformToAncestor(main.AgentMark).Transform(new Point(23, 16));
                return (innerFoot - center).Length - (hexEdge - center).Length;
            }
            var fixedCenter = Center();
            var idleClearance = Clearance();
            Require(main.ThinkingFeet.Children.OfType<UIElement>().Count(ray => ray.Visibility == Visibility.Visible) == 3 && main.CenterHexagon.Parent != main.ThinkingFeet, "六边形和三角角块没有独立图层。");
            Stopped();
            Require(main.PresentedHeight <= 100 && Descendants(main).OfType<TextBox>().Count(text => text.IsVisible && !text.IsReadOnly) == 1 && !main.TokenSettings.IsVisible &&
                !Descendants(main).Any(item => item is FrameworkElement { IsVisible: true } && (item is Slider or ComboBox || item is Button button && button != main.MarkToggle && button != main.MoreFunctions)), "入口不是单个紧凑输入框。");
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
            await main.RunRequestAsync("需要选项");
            await Render("reply-choices");
            Require(main.ReplyChoicesPane.IsVisible && main.ReplyChoiceItems.Items.Count == 2 && main.Request.IsEnabled && !main.Request.IsReadOnly, $"回答选项或自由输入不可用。pane={main.ReplyChoicesPane.Visibility}/{main.ReplyChoicesPane.IsVisible}, items={main.ReplyChoiceItems.Items.Count}, busy={main.IsBusy}, last={main.ChatHistory.LastOrDefault()}");
            main.Request.Text = "居中，字号大一点";
            await Render("reply-choices-custom-input");
            Require(main.ReplyChoicesPane.IsVisible && main.Request.Text == "居中，字号大一点", "输入自己的回答时选项消失或草稿被覆盖。");
            var choiceBounds = main.ReplyChoicesPane.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(main.ReplyChoicesPane.RenderSize));
            var inputBounds = main.Request.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(main.Request.RenderSize));
            Require(new Rect(main.ChatSurface.RenderSize).Contains(choiceBounds) && new Rect(main.ChatSurface.RenderSize).Contains(inputBounds) && !choiceBounds.IntersectsWith(inputBounds), "选项或自由输入被裁切或互相遮挡。");
            await main.RunRequestAsync(main.Request.Text);
            await Render();
            Require(!main.ReplyChoicesPane.IsVisible, "回答后过时选项没有收起。");
            await main.RunRequestAsync("需要选项");
            await Render();
            main.Request.Text = "不要改动背景";
            var item = main.ReplyChoiceItems.ItemContainerGenerator.ContainerFromIndex(0);
            var choiceButton = Descendants(item).OfType<Button>().Single();
            choiceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(600);
            await Render("reply-choice-clicked");
            Require(!main.ReplyChoicesPane.IsVisible && main.ChatHistory.Any(message => message.IsUserMessage && message.Text == "左侧\n不要改动背景"), "点击选项没有作为用户回答提交或丢失了已输入的补充。");
            File.WriteAllText(Path.Combine(output, "reply-choices.json"), JsonSerializer.Serialize(new { passed = true, choices_and_free_input = true, draft_preserved_on_click = true, no_clipping_or_overlap = true, stale_choices_hidden_after_answer = true }, JsonData.Options));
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
            Require(!SystemParameters.ClientAreaAnimation || rampAngle is > 0 and < 6.75, "起转没有经过缓入阶段。");
            await Task.Delay(180);
            await Render();
            Require(main.CurrentActivity.Length > 0 && VisibleText().SequenceEqual([main.CurrentActivity]) && main.IsThinking
                && (!SystemParameters.ClientAreaAnimation || main.ThinkingSpinSpeed > 0 && main.ThinkingRotation.Angle > 0), "处理时活动状态不符或标志没有旋转。");
            await Render("thinking");
            var thinkingAngle = main.ThinkingRotation.Angle;
            var frames = new List<object>();
            var samples = new List<(double Ms, double Angle, double Scale, double Gap)>();
            var elapsed = Stopwatch.StartNew();
            for (var frame = 0; frame < 160; frame++)
            {
                await Render("frame-" + frame.ToString("D3"));
                var matrix = main.CenterHexagon.RenderTransform.Value;
                Require((Center() - fixedCenter).Length < 0.00001 && matrix.M12 == 0 && matrix.M21 == 0, "中央六边形发生位移或跟随角块旋转。");
                var size = main.CenterScale.ScaleX;
                Require(scales.All(scale => Math.Abs(scale.ScaleX - size) < 0.00001 && Math.Abs(scale.ScaleY - size) < 0.00001) && size is >= 0.7199 and <= 1.0001, "三个角块与六边形未同步缩放或尺寸越界。");
                var footCenter = main.TopFoot.TransformToAncestor(main.AgentMark).Transform(new Point(16, 6));
                Require(Math.Abs((footCenter - fixedCenter).Length - 8.75) < 0.0001, "角块缩小改变了轨道，空隙没有通过局部收缩扩大。");
                var milliseconds = elapsed.Elapsed.TotalMilliseconds;
                var angle = main.ThinkingRotation.Angle;
                var gap = Clearance();
                samples.Add((milliseconds, angle, size, gap));
                frames.Add(new { frame, elapsed_ms = milliseconds, angle, scale = size, clearance = gap });
                await Task.Delay(35);
            }
            File.WriteAllText(Path.Combine(output, "thinking-frames.json"), JsonSerializer.Serialize(frames, JsonData.Options));
            var rotationTravel = RotationTravel(samples.Select(sample => sample.Angle).ToArray());
            Require(!SystemParameters.ClientAreaAnimation || rotationTravel >= 720, "思考标志没有持续向前旋转两圈。");
            var speeds = new List<(double Degrees, double Scale)>();
            for (var index = 4; index < samples.Count; index++)
            {
                var earlier = samples[index - 4]; var current = samples[index];
                var delta = ((current.Angle - earlier.Angle) % 360 + 360) % 360;
                speeds.Add((delta * 1000 / (current.Ms - earlier.Ms), samples.Skip(index - 4).Take(5).Average(sample => sample.Scale)));
            }
            double Median(IEnumerable<double> values)
            {
                var sorted = values.Order().ToArray();
                return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
            }
            var slowSpeed = Median(speeds.Where(speed => speed.Scale > 0.95).Select(speed => speed.Degrees));
            var fastSpeed = Median(speeds.Where(speed => speed.Scale < 0.78).Select(speed => speed.Degrees));
            var expansions = 0; var contracted = false;
            foreach (var sample in samples)
            {
                if (sample.Scale < 0.75) contracted = true;
                else if (contracted && sample.Scale > 0.96) { expansions++; contracted = false; }
            }
            Require(!SystemParameters.ClientAreaAnimation || samples.Min(sample => sample.Scale) < 0.74 && samples.Max(sample => sample.Scale) > 0.99 && expansions >= 2 && samples.Max(sample => sample.Gap) > idleClearance + 2, "周期收缩/恢复或空隙扩大不明显。");
            Require(!SystemParameters.ClientAreaAnimation || slowSpeed is > 40 and < 120 && fastSpeed is > 180 and < 280 && fastSpeed > slowSpeed * 1.8, "收缩时加速、展开时减速没有实际发生。");
            if (SystemParameters.ClientAreaAnimation)
                for (var attempt = 0; main.CenterScale.ScaleX > 0.8 && attempt < 80; attempt++) { await Task.Delay(35); await Render(); }
            var angleBeforeCancel = main.ThinkingRotation.Angle;
            var scaleBeforeCancel = main.CenterScale.ScaleX;
            var stopWatch = System.Diagnostics.Stopwatch.StartNew();
            await main.RunRequestAsync("取消");
            await Render(); // Let the cancelled planner continuation enter its finally block.
            var stopDifference = Math.Abs(main.ThinkingRotation.Angle - angleBeforeCancel) % 360;
            // Dispatcher/render latency may consume part or all of the 240ms settle.
            // Bound travel by elapsed time rather than assuming this is its first frame.
            var settleProgress = Math.Min(1, stopWatch.Elapsed.TotalMilliseconds / 240 * 2);
            Require(!main.IsThinking && (!SystemParameters.ClientAreaAnimation || Math.Min(stopDifference, 360 - stopDifference) < 120 * settleProgress + 10), "结束时仍思考或发生突然角度跳变。");
            Require(!SystemParameters.ClientAreaAnimation || Math.Abs(main.CenterScale.ScaleX - scaleBeforeCancel) < (1 - scaleBeforeCancel) * settleProgress + 0.04, "结束时大小发生突然跳变。");
            await Task.Delay(70);
            await Render("settling");
            Require(!SystemParameters.ClientAreaAnimation || stopWatch.ElapsedMilliseconds >= 240 || main.ThinkingRotation.HasAnimatedProperties && main.CenterScale.HasAnimatedProperties && main.CenterScale.ScaleX > scaleBeforeCancel && main.CenterScale.ScaleX < 1, "结束回正/恢复大小没有过渡动画。");
            await pending;
            await Render();
            Require(VisibleText().Length == 0 && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0, "取消后标志没有停止或入口没有恢复简洁状态。");
            Stopped();
            await main.RunRequestAsync("显示时钟");
            await Render();
            Require(VisibleText().Length == 0, "再次成功后仍有旧提示。");
            Stopped();
            File.WriteAllText(Path.Combine(output, "input-smoke.json"), JsonSerializer.Serialize(new { passed = true, single_input = true, idle_and_success_no_text = true, clarification_inside_input = true, typing_hides_feedback = true, planner_and_execution_errors_visible = true, cancellation_cleans_feedback = true, fixed_hexagon_position = true, hexagon_does_not_rotate = true, rotating_ray_count = 3, synchronized_local_scaling = true, thinking_rotation = SystemParameters.ClientAreaAnimation, ramp_angle = rampAngle, thinking_angle = thinkingAngle, cycle_seconds = 2.4, minimum_scale = samples.Min(sample => sample.Scale), expanded_scale = samples.Max(sample => sample.Scale), completed_expansions = expansions, idle_clearance = idleClearance, maximum_clearance = samples.Max(sample => sample.Gap), expanded_speed = slowSpeed, contracted_speed = fastSpeed, exit_transition_ms = 240, stop_has_no_angle_or_scale_jump = true, stopped_after_success_clarification_errors_cancel = true, width = main.ActualWidth, height = main.ActualHeight, main_native = DesktopLayer.VerifyStandalone(main) ? (object)new { standalone = true, diagnostic = DesktopLayer.StandaloneDiagnostic(main) } : DesktopLayer.Verify(main), frames }, JsonData.Options));
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "quit-motion.json"), JsonSerializer.Serialize(new { passed = !main.IsBusy && !main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties && main.ThinkingRotation.Angle == 0 && scales.All(scale => !scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1), shutdown_cleans_request_and_animation = true }, JsonData.Options));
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
