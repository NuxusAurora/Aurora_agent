using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit isolated UI probe, with no real AI, desktop icon changes or input injection.
internal static class MessageExpandProbe
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr window, IntPtr region);
    [DllImport("gdi32.dll")] private static extern int GetRgnBox(IntPtr region, out NativeRect bounds);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(IntPtr region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr region);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    internal static async Task RunCloseAsync(string output, MainWindow main)
    {
        Directory.CreateDirectory(output);
        try
        {
            main.ShowExternalError(string.Concat(Enumerable.Repeat("展开这句较长的说明，检查关闭时是否清理动画。", 8)));
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            await Task.Delay(80);
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
            await Task.Delay(80);
            var activeHint = main.MessageRotation.HasAnimatedProperties;
            var activeFeet = main.ThinkingRotation.HasAnimatedProperties;
            var activeBounds = !main.ChatBoundsMotionClean;
            if (SystemParameters.ClientAreaAnimation && (!activeHint || !activeFeet)) throw new InvalidOperationException("关闭验收没有同时启动提示和反向过渡。");
            if (SystemParameters.ClientAreaAnimation && !activeBounds) throw new InvalidOperationException("关闭验收没有活动的高度过渡。");
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "active-close.json"), JsonSerializer.Serialize(new
            { passed = main.MessageMotionClean && !main.ThinkingRotation.HasAnimatedProperties && main.ChatBoundsMotionClean, active_hint_before_close = activeHint, active_feet_before_close = activeFeet, active_bounds_before_close = activeBounds, bounds_timer_removed = main.ChatBoundsMotionClean, all_clocks_removed = main.MessageMotionClean }, JsonData.Options));
            main.Close();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }

    internal static async Task RunAsync(string output, MainWindow main, DesktopController controller, DesktopLayer desktop)
    {
        Directory.CreateDirectory(output);
        try
        {
            void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            var handle = new WindowInteropHelper(main).Handle;
            var originalParent = DesktopLayer.GetParent(handle);
            // Current Light windows are top-level HWNDs; older embedded windows
            // apply their viewport to the parent host instead.
            var hostHandle = originalParent == IntPtr.Zero ? handle : originalParent;
            var allocatedBounds = ShellDesktopIcons.Bounds(handle) ?? throw new InvalidOperationException("没有原生输入窗口。");
            var compactHeight = main.PresentedHeight;
            Require(!main.HistoryExpanded && compactHeight > 0, "初始窗口不是紧凑状态。");
            var viewportFrames = new List<object>();
            void CheckViewport()
            {
                var child = ShellDesktopIcons.Bounds(handle); var host = ShellDesktopIcons.Bounds(hostHandle);
                Require(DesktopLayer.GetParent(handle) == originalParent && child == allocatedBounds && host == allocatedBounds,
                    $"动画仍移动、换父或调整原生窗口：allocated={allocatedBounds}, child={child}, host={host}, parent={DesktopLayer.GetParent(handle)}, expected_parent={originalParent}, height={main.PresentedHeight}。");
                Require(DesktopLayer.IsWindowVisible(handle) && DesktopLayer.IsWindowVisible(hostHandle) && GetProp(hostHandle, "SysSetRedraw") == IntPtr.Zero, "动画隐藏窗口或暂停重绘。");
                var region = CreateRectRgn(0, 0, 0, 0);
                Require(region != IntPtr.Zero, "无法检查实际视口区域。");
                try
                {
                    var kind = GetWindowRgn(hostHandle, region); GetRgnBox(region, out var clip);
                    var scale = VisualTreeHelper.GetDpi(main).DpiScaleY;
                    var expectedTop = allocatedBounds.Height - Math.Round(main.PresentedHeight * scale) + Math.Round(6 * scale);
                    Require(kind == 3 && Math.Abs(clip.Top - expectedTop) <= 1 && Math.Abs(clip.Bottom - (allocatedBounds.Height - Math.Round(6 * scale))) <= 1, "实际裁剪没有匹配面板高度或固定下沿。");
                    Require(!PtInRegion(region, allocatedBounds.Width / 2, clip.Top - 1) && PtInRegion(region, allocatedBounds.Width / 2, (clip.Top + clip.Bottom) / 2), "隐藏区域仍在窗口区域内或可见内容被裁切。");
                    Require(!PtInRegion(region, clip.Left, clip.Top), "视口圆角区域丢失。");
                    viewportFrames.Add(new { height = main.PresentedHeight, child, host, clip_top = clip.Top, clip_bottom = clip.Bottom, visible = true, redraw_enabled = true, outside_region_excluded = true });
                }
                finally { DeleteObject(region); }
            }
            void SaveFrame(string name)
            {
                var bitmap = main.CapturePanel(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
            }
            async Task Render(string? name = null, bool settle = true)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, settle ? DispatcherPriority.ApplicationIdle : DispatcherPriority.Normal);
                if (settle)
                {
                    for (var attempt = 0; (!main.ChatBoundsMotionClean || !main.IsBusy && main.ThinkingRotation.HasAnimatedProperties) && attempt < 100; attempt++) await Task.Delay(16);
                    Require(main.ChatBoundsMotionClean && (main.IsBusy || !main.ThinkingRotation.HasAnimatedProperties), "开合动画没有结束。");
                    main.UpdateLayout();
                }
                CheckViewport();
                if (name is not null) SaveFrame(name);
            }
            void Click()
            {
                main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, main.MarkToggle));
                Require(GetProp(hostHandle, "SysSetRedraw") == IntPtr.Zero && DesktopLayer.IsWindowVisible(hostHandle), "点击后未恢复桌面容器重绘。");
            }
            IconRect Bounds() => desktop.SurfaceViewportBounds(main) ?? throw new InvalidOperationException("没有原生输入窗口。");
            await Render("idle");
            var visibilityFrames = new List<object>();
            var hiddenDuringResize = 0;
            var visibilitySource = HwndSource.FromHwnd(new WindowInteropHelper(main).Handle)!;
            IntPtr ObserveVisibility(IntPtr handle, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
            {
                if (message != 0x0005) return IntPtr.Zero;
                var visible = DesktopLayer.IsWindowVisible(hostHandle);
                if (!visible) hiddenDuringResize++;
                visibilityFrames.Add(new { host_visible = visible, redraw_suspended = GetProp(hostHandle, "SysSetRedraw") != IntPtr.Zero, child = ShellDesktopIcons.Bounds(handle), host = ShellDesktopIcons.Bounds(hostHandle) });
                return IntPtr.Zero;
            }
            visibilitySource.AddHook(ObserveVisibility);
            main.Closed += (_, _) => visibilitySource.RemoveHook(ObserveVisibility);
            // Observe the production window over time, rather than accepting a final size
            // as evidence that opening has an animation.
            var motionFrames = new List<object>();
            var intermediateHeights = new HashSet<int>();
            var bottom = Bounds().Y + Bounds().Height;
            var inputTop = main.MarkToggle.PointToScreen(new Point(0, 0)).Y;
            var motionStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            Click();
            for (var frame = 0; frame < 30; frame++)
            {
                main.UpdateLayout();
                CheckViewport();
                var bounds = Bounds();
                var frameInputTop = main.MarkToggle.PointToScreen(new Point(0, 0)).Y;
                if (Math.Abs(frameInputTop - inputTop) > 1)
                    File.WriteAllText(Path.Combine(output, "input-position.json"), JsonSerializer.Serialize(new { frame, inputTop, frameInputTop, height = main.PresentedHeight, inputRow = main.InputRow.ActualHeight, composer = main.Composer.ActualHeight, composerTop = main.Composer.PointToScreen(new Point()).Y, surfaceTop = main.ChatSurface.PointToScreen(new Point()).Y, surfaceHeight = main.ChatSurface.ActualHeight, markHeight = main.MarkToggle.ActualHeight, markMargin = main.MarkToggle.Margin.ToString(), bounds }, JsonData.Options));
                motionFrames.Add(new { frame, milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(motionStarted).TotalMilliseconds, height = main.PresentedHeight, bounds, input_top = frameInputTop });
                if (main.PresentedHeight > compactHeight + 1 && !main.ChatBoundsMotionClean) intermediateHeights.Add((int)Math.Round(main.PresentedHeight));
                Require(Math.Abs(bounds.Y + bounds.Height - bottom) <= 1, "开合动画移动了下沿。");
                Require(Math.Abs(frameInputTop - inputTop) <= 1, "开合动画移动了单行输入位置。");
                if (frame < 18) SaveFrame("opening-" + frame.ToString("D2"));
                await Task.Delay(16);
            }
            File.WriteAllText(Path.Combine(output, "opening-motion.json"), JsonSerializer.Serialize(new { intermediate_heights = intermediateHeights.Count, frames = motionFrames }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "native-visibility.json"), JsonSerializer.Serialize(new { hidden_during_resize = hiddenDuringResize, frames = visibilityFrames }, JsonData.Options));
            Require(hiddenDuringResize == 0, "展开每帧使桌面容器不可见：暂停重绘删除了WS_VISIBLE。");
            Require(!SystemParameters.ClientAreaAnimation || intermediateHeights.Count >= 3, "聊天高度直接跳到最终值，没有展开动画。");
            var fullHistoryHeight = main.PresentedHeight;
            Require(main.ChatBoundsMotionClean && fullHistoryHeight > compactHeight, "展开没有到达最终高度。");
            Click();
            var closingStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            var closingHeights = new HashSet<int>();
            var closingFrames = new List<object>();
            for (var frame = 0; frame < 30; frame++)
            {
                main.UpdateLayout(); var bounds = Bounds();
                CheckViewport();
                closingFrames.Add(new { frame, milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(closingStarted).TotalMilliseconds, height = main.PresentedHeight, bounds, history_visible = main.HistoryPane.IsVisible });
                if (main.PresentedHeight > compactHeight + 1 && main.PresentedHeight < fullHistoryHeight - 1) closingHeights.Add((int)Math.Round(main.PresentedHeight));
                Require(Math.Abs(bounds.Y + bounds.Height - bottom) <= 1, "收起动画移动了下沿。");
                if (!main.ChatBoundsMotionClean) Require(main.HistoryPane.IsVisible && !main.HistoryPane.IsHitTestVisible, "收起期间提前隐藏记录或仍可操作。");
                if (frame < 18) SaveFrame("closing-" + frame.ToString("D2"));
                await Task.Delay(16);
            }
            File.WriteAllText(Path.Combine(output, "closing-motion.json"), JsonSerializer.Serialize(new { intermediate_heights = closingHeights.Count, frames = closingFrames }, JsonData.Options));
            Require(!SystemParameters.ClientAreaAnimation || closingHeights.Count >= 3, "聊天高度直接收起，没有收起动画。");
            Require(main.PresentedHeight == compactHeight && main.ChatBoundsMotionClean && !main.HistoryPane.IsVisible, "收起未完成清理。");
            Click(); await Task.Delay(70);
            var reverseHeight = main.PresentedHeight;
            Click();
            Require(Math.Abs(main.PresentedHeight - reverseHeight) <= 0.01, "快速反向跳到目标高度。");
            await Task.Delay(70); var reopeningHeight = main.PresentedHeight; Click();
            Require(Math.Abs(main.PresentedHeight - reopeningHeight) <= 0.01, "再次展开没有衔接当前高度。");
            await Render();
            Require(main.HistoryExpanded && main.PresentedHeight == fullHistoryHeight, "旧开合回调覆盖了最新选择。");
            Click(); await Render();
            var compactBounds = Bounds();
            var compactInputTop = main.MarkToggle.PointToScreen(new Point(0, 0)).Y;
            try
            {
                desktop.Reveal(main, -1);
                throw new InvalidOperationException("无效高度未被拒绝。");
            }
            catch (ArgumentException) { }
            var compactHost = hostHandle;
            Require(GetProp(compactHost, "SysSetRedraw") == IntPtr.Zero && DesktopLayer.IsWindowVisible(compactHost), "尺寸变更失败后留下禁用重绘的容器。");
            var resizeFrames = new List<object>();
            var exposedResizeFrames = 0;
            var source = HwndSource.FromHwnd(new WindowInteropHelper(main).Handle)!;
            IntPtr ObserveResize(IntPtr handle, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
            {
                if (message != 0x0005) return IntPtr.Zero; // WM_SIZE, before WPF's synchronous child-window present.
                var host = hostHandle;
                var childBounds = ShellDesktopIcons.Bounds(handle);
                var hostBounds = ShellDesktopIcons.Bounds(host);
                var redrawSuspended = GetProp(host, "SysSetRedraw") != IntPtr.Zero;
                if (childBounds is { } child && hostBounds is { } parent && child.Height != parent.Height && !redrawSuspended)
                    exposedResizeFrames++;
                resizeFrames.Add(new { child = childBounds, host = hostBounds, redraw_suspended = redrawSuspended });
                return IntPtr.Zero;
            }
            source.AddHook(ObserveResize);
            main.Closed += (_, _) => source.RemoveHook(ObserveResize);
            Require(main.MarkToggle.IsEnabled && main.ChatHistory.Count == 0 && !main.HistoryExpanded, "空会话不能点击标志。");
            Click();
            var firstFrame = new
            {
                requested_height = main.PresentedHeight, layout_height = main.ActualHeight,
                content_height = ((FrameworkElement)main.Content).ActualHeight,
                native_bounds = Bounds(), input_top = main.MarkToggle.PointToScreen(new Point(0, 0)).Y
            };
            File.WriteAllText(Path.Combine(output, "first-frame.json"), JsonSerializer.Serialize(firstFrame, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "resize-frames.json"), JsonSerializer.Serialize(new { exposed_resize_frames = exposedResizeFrames, frames = resizeFrames }, JsonData.Options));
            Require(exposedResizeFrames == 0, "WPF 正在同步绘制新尺寸，但原生容器仍显示旧尺寸，暴露了中间帧。");
            Require(Math.Abs(firstFrame.input_top - compactInputTop) <= 1, "展开首帧移动了底部输入行。");
            await Render("empty-history");
            Require(main.HistoryExpanded && main.HistoryPane.IsVisible && main.HistoryEmpty.IsVisible && main.PresentedHeight > compactHeight, "空会话未展开记录视图。");
            Click(); await Render();
            main.ShowExternalError("请稍后再试。");
            await Render("short");
            await Task.Delay(400);
            Require(!main.MessageOverflow && !main.MessageExpanded && main.MarkToggle.IsEnabled && main.MessageMotionClean, "短句错误启动展开提示。");
            Click(); await Render();
            Require(main.HistoryExpanded && main.PresentedHeight > compactHeight && !main.MessageExpanded && main.ChatHistory.Single().Text == "请稍后再试。", "短句时不能查看聊天记录。");
            var messageBody = Descendants(main.HistoryItems).OfType<ResultMessageView>().SingleOrDefault();
            Require(messageBody is { IsReadOnly: true } && messageBody.IsVisible, "聊天正文不能选中或不是只读文字。");
            messageBody!.Focus();
            var textStart = messageBody.Document.ContentStart.GetNextInsertionPosition(System.Windows.Documents.LogicalDirection.Forward)!;
            messageBody.Selection.Select(textStart.GetPositionAtOffset(1)!, textStart.GetPositionAtOffset(4)!);
            Require(messageBody.Selection.Text == "稍后再", "聊天正文不能部分选择。");
            await Render("text-selected");
            Require(ApplicationCommands.Copy.CanExecute(null, messageBody) && !ApplicationCommands.Paste.CanExecute(null, messageBody) && !ApplicationCommands.Cut.CanExecute(null, messageBody), "文字复制或只读命令状态错误。");
            var clipboard = Clipboard.GetDataObject();
            try
            {
                ApplicationCommands.Copy.Execute(null, messageBody);
                Require(Clipboard.GetText() == "稍后再", "复制没有写入选中文字。");
            }
            finally { if (clipboard is null) Clipboard.Clear(); else Clipboard.SetDataObject(clipboard, true); }
            ApplicationCommands.SelectAll.Execute(null, messageBody);
            Require(messageBody.Selection.Text.TrimEnd('\r', '\n') == main.ChatHistory.Single().Text && main.ChatHistory.Single().Text == "请稍后再试。", "全选改变了聊天记录或缺失文字。");
            messageBody.Selection.Select(textStart, textStart);
            main.Request.Focus();
            Click(); await Task.Delay(400); await Render();
            const string sentence = "可以把时钟放到左上角，歌词放到右侧，再在底栏里保留 Codex、Bilibili、Word 和 VS Code。你也可以继续告诉我每个组件的位置、大小和颜色，我会按你的要求逐项调整，并保留这段完整说明。";
            main.ShowExternalError(sentence);
            await Render("overflow");
            Require(main.FullFeedback == sentence && main.Feedback.Text == sentence && main.MessageOverflow && !main.MessageExpanded && main.PresentedHeight == compactHeight, "长句内容丢失或自动展开。");
            await Task.Delay(120); await Render(); var hintFrom = main.MessageRotation.Angle;
            await Task.Delay(120); await Render("hint"); var hintTo = main.MessageRotation.Angle;
            Require(!SystemParameters.ClientAreaAnimation || hintTo > hintFrom && main.ThinkingRotation.Angle == 0, "没有单独旋转中央六边形。");
            var fixedCenter = main.CenterHexagon.TransformToAncestor(main.AgentMark).Transform(new Point(16, 16));
            Require((fixedCenter - new Point(14, 14)).Length < 0.001, "六边形旋转偏离标志中心。");
            Click(); await Task.Delay(140); await Render("expanded", settle: false);
            var reversedAngle = main.ThinkingRotation.Angle;
            var expandedBounds = Bounds();
            Require(main.HistoryExpanded && main.PresentedHeight > compactHeight && main.ChatHistory[^1].Text == sentence && !main.FeedbackScroll.IsVisible && !main.MessageRotation.HasAnimatedProperties, "点击后未在记录里展开完整文字或六边形未停止提示。");
            Require(!SystemParameters.ClientAreaAnimation || reversedAngle < -1, "外侧三角块没有反向旋转。");
            var dpi = VisualTreeHelper.GetDpi(main).DpiScaleY;
            Require(expandedBounds.Width == compactBounds.Width && Math.Abs(expandedBounds.Height - main.PresentedHeight * dpi) <= 1 && Math.Abs((expandedBounds.Y + expandedBounds.Height) - (compactBounds.Y + compactBounds.Height)) <= 1, "展开原生容器未同步变大或下沿移动。");
            object expandedNative;
            if (desktop.IsStandalone(main))
            {
                Require(DesktopLayer.VerifyStandalone(main), "展开后丢失原生独立窗口属性。");
                expandedNative = new { standalone = true, diagnostic = DesktopLayer.StandaloneDiagnostic(main) };
            }
            else expandedNative = DesktopLayer.Verify(main);
            await Task.Delay(280); await Render();
            Require(main.MessageMotionClean && main.ThinkingRotation.Angle == 0, "展开过渡未清理。");
            Click(); await Render("collapsed");
            Require(!main.HistoryExpanded && main.PresentedHeight == compactHeight && main.FullFeedback == sentence, "第二次点击没有收起或丢失全文。");
            // Rapid toggles must reverse from the current angle, retain final state,
            // and finish at a symmetric resting orientation without a stale callback.
            // Start a fresh motion before reversing it while both transitions run.
            Click(); await Task.Delay(70); var beforeRapid = main.ThinkingRotation.Angle;
            var rapidStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            Click(); await Render(settle: false); var afterRapid = main.ThinkingRotation.Angle;
            Require(!SystemParameters.ClientAreaAnimation || Math.Abs(afterRapid - beforeRapid) < 12,
                $"连续点击出现角度跳变：before={beforeRapid}, after={afterRapid}, elapsed_ms={System.Diagnostics.Stopwatch.GetElapsedTime(rapidStarted).TotalMilliseconds}。");
            await Task.Delay(450); await Render();
            Require(!main.HistoryExpanded && main.ThinkingRotation.Angle == 0 && main.MessageOverflow, "连续点击留下过渡或旧状态。");
            main.Request.Text = sentence;
            await Render("long-input");
            Click(); await Task.Delay(400); await Render("input-expanded");
            Require(main.MessageExpanded && main.Request.Text == sentence && main.Request.TextWrapping == TextWrapping.Wrap && !main.Feedback.IsVisible, "长输入不能完整展开或旧提示叠加。");
            main.Request.Text = "左上角";
            await Render();
            Require(!main.MessageExpanded && !main.MessageOverflow && main.HistoryExpanded && main.MessageMotionClean, "改成短输入关闭了正在浏览的聊天记录。");
            Click(); await Task.Delay(400); await Render();
            main.Request.Clear();
            var enormous = string.Join('\n', Enumerable.Repeat(sentence, 18));
            main.ShowExternalError(enormous); await Render(); Click(); await Task.Delay(400); await Render("scrollable");
            Require(main.HistoryExpanded && main.PresentedHeight <= Math.Min(440, SystemParameters.WorkArea.Height / 2 - 48) && main.FullFeedback == enormous && main.ChatHistory[^1].Text == enormous && main.HistoryScroll.ScrollableHeight > 0 && !main.FeedbackScroll.IsVisible, "超长记录丢失、重复展示或超出可用空间。");
            main.HistoryScroll.ScrollToBottom(); await Render();
            Require(main.HistoryScroll.VerticalOffset > 0, "超长记录不可滚动查看末尾。");
            Require(main.HistoryScroll.ScrollableHeight > 0, "超长聊天记录不能滚动。");
            main.HistoryScroll.ScrollToTop(); await Render();
            var longBody = Descendants(main.HistoryItems).OfType<ResultMessageView>().Single(value => value.Text == enormous);
            longBody.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            await Render();
            Require(main.HistoryScroll.VerticalOffset > 0, "在聊天文字上滚轮不能滚动整份记录。");
            main.HistoryScroll.ScrollToTop(); await Render();
            main.ShowExternalError("滚动位置应保留。"); await Render();
            Require(main.HistoryScroll.VerticalOffset == 0, "新消息打断了旧记录的浏览位置。");
            Click(); await Task.Delay(400); await Render();
            var beforeSuccess = main.ChatHistory.Count;
            await main.RunRequestAsync("显示时钟"); await Render();
            Require(main.ChatHistory.Count == beforeSuccess + 2 && main.ChatHistory[^2] == new ChatMessage(main.UserDisplayName, "显示时钟", true) && main.ChatHistory[^1].Speaker == "Aurora" && main.ChatHistory[^1].Text.Length > 0 && main.PresentedHeight == compactHeight, "成功请求未成对记录或紧凑入口自动展开。");
            await main.RunRequestAsync("需要补充");
            await main.RunRequestAsync("连接失败");
            await main.RunRequestAsync("无效操作");
            Require(main.ChatHistory.Any(message => message.Text == "想把时钟放在哪一侧？") && main.ChatHistory.Any(message => message.Text == "暂时无法连接，请稍后再试。") && controller.Snapshot.Widgets.Count(widget => widget.Kind == "clock") == 1, "澄清/失败未保留或拒绝的操作被执行。");
            main.Request.Text = sentence; await Render();
            var pending = main.RunRequestAsync("等待"); await Task.Delay(280); await Render("thinking-priority");
            Require(main.IsThinking && main.MessageMotionClean && main.MessageRotation.Angle == 0 && main.PresentedHeight == compactHeight, "提交时未清理提示/展开动画。");
            main.Request.Text = sentence; await Render(); Click(); await Render();
            Require(main.MessageExpanded && main.IsThinking && main.MessageRotation.Angle == 0 && (!SystemParameters.ClientAreaAnimation || main.ThinkingRotation.Angle > 0), "思考时查看长输入干扰了原来的正向旋转。");
            await main.RunRequestAsync("取消"); await pending; await Render("cancelled");
            Require(!main.IsThinking && main.HistoryExpanded && main.MessageMotionClean && !main.MessageOverflow && main.ChatHistory[^2] == new ChatMessage(main.UserDisplayName, "取消", true) && main.ChatHistory[^1].Text.Contains("已停止"), "取消丢失聊天记录或仍然旋转。");
            main.Request.Text = "保留这段草稿";
            Click(); await Task.Delay(400); await Render("history-collapsed");
            Require(main.PresentedHeight == compactHeight && !main.HistoryExpanded && main.Request.Text == "保留这段草稿", $"收起记录影响草稿：height={main.PresentedHeight}, expanded={main.HistoryExpanded}, draft={main.Request.Text}");
            main.Request.Clear();
            File.WriteAllText(Path.Combine(output, "resize-frames.json"), JsonSerializer.Serialize(new { exposed_resize_frames = exposedResizeFrames, frames = resizeFrames }, JsonData.Options));
            Require(resizeFrames.Count == 0 && exposedResizeFrames == 0 && hiddenDuringResize == 0, "开合仍调整原生窗口大小或隐藏容器。");
            File.WriteAllText(Path.Combine(output, "viewport-frames.json"), JsonSerializer.Serialize(new { passed = true, hidden_during_resize = hiddenDuringResize, native_resize_events = visibilityFrames.Count, frames = viewportFrames }, JsonData.Options));
            File.WriteAllText(Path.Combine(output, "message-expand.json"), JsonSerializer.Serialize(new
            {
                passed = true, full_text_preserved = true, short_text_no_hint = true,
                overflow_hexagon_rotation = SystemParameters.ClientAreaAnimation, hint_from = hintFrom, hint_to = hintTo,
                reverse_feet_on_click = SystemParameters.ClientAreaAnimation, reversed_angle = reversedAngle,
                click_expands_second_click_collapses = true, rapid_click_continuity = true,
                editable_long_input = true, long_text_scrolls = true, thinking_takes_priority = true,
                cancellation_cleans_expansion = true, width = main.Width, compact_height = compactHeight,
                empty_history_opens = true, history_preserves_success_clarification_and_errors = true,
                history_scroll_preserves_reader_position = true, cancellation_is_recorded = true,
                history_keeps_draft = true, isolated_probe_history = true,
                history_text_selects = true, history_text_copies = true, history_text_read_only = true,
                history_text_wheel_scrolls_transcript = true,
                resize_frames_checked = resizeFrames.Count, exposed_resize_frames = exposedResizeFrames,
                redraw_always_enabled_including_failure = true, input_fixed_in_first_frame = true,
                viewport_frames_checked = viewportFrames.Count, native_extent_fixed = true,
                smooth_opening_heights = intermediateHeights.Count, smooth_closing_heights = closingHeights.Count,
                rapid_height_reversal = true, bounds_timer_removed = main.ChatBoundsMotionClean,
                compact_bounds = compactBounds, expanded_bounds = expandedBounds, expanded_native = expandedNative
            }, JsonData.Options));
            main.Closed += (_, _) => File.WriteAllText(Path.Combine(output, "message-close.json"), JsonSerializer.Serialize(new { passed = main.MessageMotionClean && !main.IsBusy && !main.ThinkingRotation.HasAnimatedProperties && main.ChatHistory.Count == 0, closes_all_message_motion = main.MessageMotionClean, history_cleared = main.ChatHistory.Count == 0 }, JsonData.Options));
            // Existing thinking/clarification/error lifecycle checks run on this same
            // isolated production window; they finish by quitting the application.
            await InputProbe.RunAsync(Path.Combine(output, "input"), main, controller);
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
