using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Isolated real WPF surface; no account, provider, desktop operations or user data.
internal static class ProjectConversationProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); var exit = 0;
        void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException(label); checks.Add(label); }
        var area = SystemParameters.WorkArea; var screen = new ScreenArea(area.Left, area.Top, area.Width, area.Height);
        var data = Path.Combine(output, "data"); var layer = new DesktopLayer();
        using var host = new WidgetHost(new TestMusicViewSource(), layer);
        var controller = new DesktopController(DesktopState.Initial, screen, new StateStore(data, screen), host, new NoExternal());
        var planners = new Dictionary<string, WaitingPlanner>();
        using var hub = new ProjectConversationHub(AgentModePaths.DataRoot(data, AgentVariant.Pro), Path.Combine(output, "Alpha"), controller, screen, null,
            (session, _) => { var planner = new WaitingPlanner(); planners[session.Definition.Id] = planner; return new(planner); });
        var main = new MainWindow(controller, host, new WaitingPlanner(), screen, "", new(data));
        main.PreviewTextInput += (_, e) => e.Handled = true; main.PreviewKeyDown += (_, e) => e.Handled = true;
        try
        {
            main.BindAgentModes(data, _ => new WaitingPlanner());
            main.BindProWindowSize(new(data, "pro-chat")); main.BindWindowPin(new(data));
            var personalization = new PersonalizationPreferences(data);
            main.BindPersonalization(personalization, "jacky"); main.BindProjectConversations(hub);
            main.Show(); layer.AttachStandalone(main, main.Left, main.Top, main.PresentedHeight);
            main.BindSurfaceResize((width, height, x, y) => layer.ResizeSurface(main, width, height, x, y));
            main.BindVariantHost(standalone => layer.SetStandalone(main, standalone));
            await Render(main);
            Check(main.LightAccountCompact.IsVisible, "compact Light exposes its account avatar at the right edge");
            main.SelectAgentVariant(AgentVariant.Pro, false); await Render(main);
            Check(main.ProSend.Background == main.UserBubbleBrush && main.ProSend.Foreground == main.UserBubbleInk
                && main.ProSendArrow.IsVisible && !main.ProStopGlyph.IsVisible,
                "idle send control follows the user's selected accent and readable icon color");
            foreach (var color in new[] { "#22C55E", "#A78BFA", "#F0F2F5" })
            {
                personalization.Save("jacky", null, color); main.BindPersonalization(personalization, "jacky"); await Render(main);
                Check(main.ProSend.Background is SolidColorBrush { Color: var accent } && accent == (Color)ColorConverter.ConvertFromString(color)
                    && main.ProSend.Foreground == main.UserBubbleInk, "send control updates live for selected accent " + color);
            }
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !SystemParameters.HighContrast)
            {
                // Caption color is documented as set-only; inspect rendered native pixels, not an unsupported DWM getter.
                var framePath = Path.Combine(output, "dark-native-frame.png"); WorkWindowProbe.Capture(main, framePath, true);
                using var frameFile = File.OpenRead(framePath);
                var frame = BitmapFrame.Create(frameFile, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0); var pixel = new byte[4];
                bgra.CopyPixels(new Int32Rect(bgra.PixelWidth / 2, 30, 1, 1), pixel, 4, 0);
                Check(pixel.Take(3).All(channel => channel < 80) && main.WindowStyle == WindowStyle.SingleBorderWindow, $"native Windows caption is visibly dark and retains the system frame (BGR={string.Join(',', pixel.Take(3))})");
            }
            var first = hub.Active;
            main.Request.Text = "Alpha 草稿";
            hub.NewChat(first.Project.Id); var sibling = hub.Active; sibling.Draft = "Alpha pending";
            hub.AddProject(Path.Combine(output, "Beta")); var second = hub.Active; second.Draft = "Beta pending";
            hub.NewChat(second.Project.Id).Draft = "Beta spare"; hub.Select(first.Definition.Id); await Render(main);
            Check(main.Request.Text == "Alpha 草稿" && hub.Store.Projects.Count == 2 && hub.Store.Chats.Count == 4,
                "two real projects and four conversations render with selected draft restored");
            main.Throttle.SelectGear(1); await Task.Delay(400); await Render(main);
            Check(first.Thinking.Gear == 1 && sibling.Thinking.Gear == 3 && second.Thinking.Gear == 3,
                "editing a conversation's throttle changes only its own preference");
            hub.Select(second.Definition.Id); await Render(main);
            Check(main.Throttle.SelectedGear == 3, "selecting another conversation restores its independent default gear");
            main.Throttle.SelectGear(4); await Task.Delay(400); await Render(main);
            hub.Select(first.Definition.Id); await Render(main);
            Check(main.Throttle.SelectedGear == 1 && main.Throttle.CurrentGearLabel.Text == "low"
                && new ThinkingPreferences(second.DataRoot).Gear == 4, "switching back restores low while the other conversation keeps ultra on disk");
            main.ThrottleToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            hub.Select(second.Definition.Id); await Render(main);
            Check(!main.Throttle.IsVisible && main.ThrottleToggle.IsVisible && second.Thinking.Gear == 4,
                "changing conversations while collapsed keeps the reveal button and does not change either gear");
            main.ThrottleToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.Throttle.IsVisible && main.Throttle.SelectedGear == 4 && main.Throttle.CurrentGearLabel.Text == "ultra",
                "reopening reveals the newly selected conversation's own gear");
            hub.Select(first.Definition.Id); first.Thinking.Select(3); await Render(main);
            // Return the mark tests below to their original default-speed fixture.
            Check(hub.Store.Projects.Select(project => project.Name).SequenceEqual(new[] { "Alpha", "Beta" }), "project rows take their names directly from selected folders");
            var blank = hub.NewChat(first.Project.Id); hub.Select(first.Definition.Id); await Render(main);
            Check(hub.Store.Chats.Count == 4 && !hub.Store.Chats.Any(chat => chat.Id == blank.Definition.Id) && Directory.Exists(first.Project.Directory), "leaving a truly empty new chat removes only its registration and leaves the project directory intact");
            var modeBlank = hub.NewChat(first.Project.Id); await Render(main);
            main.SelectAgentVariant(AgentVariant.Light, false); await Render(main);
            Check(!hub.Store.Chats.Any(chat => chat.Id == modeBlank.Definition.Id), "leaving Pro for Light also cleans an untouched empty conversation");
            main.SelectAgentVariant(AgentVariant.Pro, false); hub.Select(first.Definition.Id); await Render(main);
            Check(main.LegacySidebar.Visibility == Visibility.Collapsed && main.ProjectBrowser.IsVisible && !main.MoreFunctions.IsVisible && main.AttachFiles.IsVisible,
                "production sidebar replaces legacy controls, plus is visible and duplicate settings entry is absent");
            CheckToolbarAlignment(main, "wide");
            Check(!Descendants(main.ProjectBrowser).OfType<TextBlock>().Any(text => text.Text == "A")
                && !Descendants(main.LegacySidebar).OfType<TextBlock>().Any(text => text.Text == "A"), "both sidebar surfaces omit the decorative top-left A and retain the account avatar");
            var folder = Descendants(main.ProjectBrowser).OfType<Expander>().First();
            var expandToggle = (System.Windows.Controls.Primitives.ToggleButton)folder.Template.FindName("ExpandToggle", folder);
            var chevron = (System.Windows.Shapes.Path)expandToggle.Template.FindName("Chevron", expandToggle);
            Check(folder.IsExpanded && chevron.RenderTransform is RotateTransform { Angle: 90 }
                && System.Windows.Automation.AutomationProperties.GetName(expandToggle) == "收起项目", "expanded project uses a fine rounded vector chevron with the collapse label");
            expandToggle.Focus(); await Render(main);
            var focusSurface = (Border)expandToggle.Template.FindName("ChevronSurface", expandToggle);
            Check(expandToggle.IsKeyboardFocused && focusSurface.BorderBrush is SolidColorBrush { Color: var focusColor } && focusColor == Color.FromRgb(165, 165, 165), "project disclosure keeps visible keyboard focus feedback");
            var toggleProvider = (System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(expandToggle).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle);
            var reveal = (Border)folder.Template.FindName("Contents", folder);
            var expandedHeight = reveal.ActualHeight;
            toggleProvider.Toggle();
            if (SystemParameters.ClientAreaAnimation)
            {
                await Task.Delay(65); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.Render);
                Check(reveal.HasAnimatedProperties && reveal.Height > 0 && reveal.Height < expandedHeight && !reveal.IsHitTestVisible,
                    "project collapse reveals intermediate heights and disables hidden row interaction");
                var reversingHeight = reveal.Height;
                toggleProvider.Toggle();
                Check(Math.Abs(reveal.Height - reversingHeight) < 1, "project reversal continues from the current animated height");
                await Task.Delay(260); await Render(main);
                Check(folder.IsExpanded && double.IsNaN(reveal.Height) && !reveal.HasAnimatedProperties,
                    "project expansion releases its clock and restores automatic content sizing");
                toggleProvider.Toggle();
            }
            await Task.Delay(260); await Render(main);
            Check(!folder.IsExpanded && !((FrameworkElement)folder.Content).IsVisible && chevron.RenderTransform is RotateTransform { Angle: 0 }
                && System.Windows.Automation.AutomationProperties.GetName(expandToggle) == "展开项目", "project disclosure collapses its content and points right with the expand label");
            Capture(main.ProjectBrowser, Path.Combine(output, "sidebar-collapsed.png"));
            hub.NewChat(first.Project.Id); hub.Select(first.Definition.Id); await Render(main);
            folder = Descendants(main.ProjectBrowser).OfType<Expander>().First();
            Check(!folder.IsExpanded, "project disclosure preserves its collapsed state through sidebar reconstruction");
            expandToggle = (System.Windows.Controls.Primitives.ToggleButton)folder.Template.FindName("ExpandToggle", folder);
            ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(expandToggle).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).Toggle(); await Render(main);
            Check(folder.IsExpanded && ((FrameworkElement)folder.Content).IsVisible, "project disclosure expands again through its original two-way binding");
            await Task.Delay(260); await Render(main);
            Capture(main.ProjectBrowser, Path.Combine(output, "sidebar-expanded.png"));
            var attachment = Path.Combine(first.Project.Directory, "bubble_sort.py"); File.WriteAllText(attachment, "# fixture");
            first.AddAttachment(attachment); await Render(main);
            Check(main.AttachmentItems.Items.Count == 1 && main.AttachmentItems.IsVisible, "local attachment appears only in owning composer");
            main.Request.Text = "用 Python 写冒泡排序"; var run1 = main.RunRequestAsync(main.Request.Text);
            await planners[first.Definition.Id].Started.Task;
            await Render(main);
            Check(main.MarkToggle.IsVisible, "Pro retains its visible Aurora rotating mark alongside attachments");
            var markBounds = main.MarkToggle.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.MarkToggle.RenderSize));
            var addBounds = main.AttachFiles.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.AttachFiles.RenderSize));
            Check(!markBounds.IntersectsWith(addBounds), "Aurora mark and attachment plus have separate non-overlapping hit targets");
            if (SystemParameters.ClientAreaAnimation)
            {
                var firstAngle = main.ThinkingRotation.Angle; await Task.Delay(300);
                Check(main.IsThinking && main.ThinkingSpinSpeed > 0 && Math.Abs(main.ThinkingRotation.Angle - firstAngle) > 0.5,
                    "visible Pro mark actually rotates while the selected conversation is running");
            }
            Capture(main.Composer, Path.Combine(output, "pro-rotating-mark.png"));
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.WindowState != WindowState.Minimized && first.IsBusy && main.HistoryExpanded, "Pro mark click keeps the window and running conversation open");
            if (SystemParameters.ClientAreaAnimation)
            {
                Check(main.ProClickRotation.HasAnimatedProperties, "Pro click starts a separate one-turn animation while thinking");
                await Task.Delay(800); await Render(main);
                Check(!main.ProClickRotation.HasAnimatedProperties && main.ProClickRotation.Angle == 0 && main.IsThinking,
                    "one-turn animation releases its clock without interrupting thinking");
            }
            Check(first.Definition.Title == "用 Python 写冒泡排序", "new conversation title defaults to its first user submission");
            second.Draft = ""; hub.Select(second.Definition.Id); await Render(main);
            Check(main.Request.Text.Length == 0 && main.AttachmentItems.Items.Count == 0, "switching does not copy draft or attachments");
            main.Request.Text = "检查项目文件"; var run2 = main.RunRequestAsync(main.Request.Text);
            await planners[second.Definition.Id].Started.Task; await Render(main);
            Check(first.IsBusy && second.IsBusy && !run1.IsCompleted && !run2.IsCompleted, "two real requests stay pending through view switching");
            Check(Descendants(main.ProjectBrowser).OfType<Button>().Count(button => System.Windows.Automation.AutomationProperties.GetHelpText(button) == "正在运行") == 2,
                "exactly the two live conversation rows show running indicators");
            Capture(main.WindowClientArea, Path.Combine(output, "projects-running.png"));
            WorkWindowProbe.Capture(main, Path.Combine(output, "dark-native-frame.png"), true);
            var titleRow = Descendants(main.ProjectBrowser).OfType<Button>().Single(button => button.Tag as string == second.Definition.Id);
            ((MenuItem)titleRow.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); await Render(main);
            var titleEditor = Descendants(main.ProjectBrowser).OfType<TextBox>().Single(editor => System.Windows.Automation.AutomationProperties.GetName(editor) == "对话标题");
            titleEditor.Text = "手动标题"; Capture(main.ProjectBrowser, Path.Combine(output, "rename-conversation.png"));
            titleEditor.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); await Render(main);
            Check(second.Definition.Title == "手动标题" && main.ProConversationTitle.Text == "手动标题" && second.IsBusy, "row rename updates active title without interrupting the running conversation");
            Check(main.LightAccountTop.IsVisible && !main.ProjectBrowser.Account.IsVisible && Grid.GetColumn(main.LightAccountTop) == 3,
                "Pro shows one account avatar beside the mode switch at top right");
            main.LightAccountTop.AvatarButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.LightAccountTop.AccountPopup.IsOpen && main.LightAccountTop.AccountName.Text == "jacky", "avatar opens real configured nickname and account menu");
            Capture((FrameworkElement)main.LightAccountTop.AccountPopup.Child, Path.Combine(output, "avatar-menu.png"));
            main.LightAccountTop.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.MoreFunctionsMenu.IsOpen && !main.LightAccountTop.AccountPopup.IsOpen && main.MoreFunctionsMenu.PlacementTarget == main.LightAccountTop.AvatarButton,
                "avatar settings opens existing functional settings menu");
            Capture(main.MoreFunctionsMenu, Path.Combine(output, "settings-menu.png")); main.MoreFunctionsMenu.IsOpen = false;
            planners[first.Definition.Id].Complete.SetResult("Python 源码已返回到 Alpha 对话。"); await run1; await Render(main);
            Check(!first.IsBusy && second.IsBusy && !main.ChatHistory.Any(message => message.Text.Contains("Python 源码已返回")), "background completion never appears in selected other conversation");
            await main.RunRequestAsync("取消"); await run2; await Render(main);
            hub.Select(first.Definition.Id); await Render(main);
            Check(main.ChatHistory.Any(message => message.Text.Contains("Python 源码已返回")) && !hub.AnyBusy, "returning shows owning result and stops only completed indicators");
            Check(!main.IsThinking && !main.ThinkingRotation.HasAnimatedProperties, "completed conversation releases the mark rotation clock");
            first.Append("Aurora", "要采用哪种实现？\n1. 简单版\n2. 完整版"); await Render(main);
            Check(main.ReplyChoicesPane.IsVisible && main.ReplyChoiceItems.Items.Count == 2 && main.Request.IsEnabled, "Pro displays answer choices alongside an editable composer");
            Capture(main.WindowClientArea, Path.Combine(output, "pro-reply-choices.png"));
            var staleChoice = Descendants(main.ReplyChoiceItems).OfType<Button>().First();
            hub.Select(second.Definition.Id); await Render(main);
            Check(!main.ReplyChoicesPane.IsVisible, "answer choices never leak into another conversation");
            var unrelatedCount = second.History.Count;
            staleChoice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(second.History.Count == unrelatedCount && !second.IsBusy, "detached option clicks cannot submit to a different conversation");
            hub.Select(first.Definition.Id); await Render(main);
            Check(main.ReplyChoicesPane.IsVisible, "returning to an unanswered conversation restores its choices");
            main.Request.Text = "Pro 独立草稿"; main.SelectAgentVariant(AgentVariant.Light, false); await Render(main);
            Check(main.Request.Text.Length == 0 && !main.ChatHistory.Any(message => message.Text.Contains("Python 源码已返回")) && !main.AttachFiles.IsVisible,
                "Light retains independent input and transcript with no Pro attachment control");
            Check(!main.ReplyChoicesPane.IsVisible, "Light does not display the pending Pro question");
            Check(main.LightAccountCompact.IsVisible && main.LightAccountCompact.AccountName.Text == "jacky", "Light uses the same real account identity as Pro");
            main.LightAccountCompact.AvatarButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.LightAccountCompact.AccountPopup.IsOpen, "compact Light avatar opens its account menu");
            var avatarBounds = main.LightAccountCompact.TransformToAncestor(main.ChatSurface).TransformBounds(new Rect(main.LightAccountCompact.RenderSize));
            Check(main.PresentedHeight >= 52 && main.LightAccountCompact.ActualHeight >= 34
                && new Rect(1, 1, main.ChatSurface.ActualWidth - 2, main.ChatSurface.ActualHeight - 2).Contains(avatarBounds),
                "Light has enough height to keep the complete avatar inside its border");
            Capture(main.ChatSurface, Path.Combine(output, "light-compact-avatar.png")); main.LightAccountCompact.CloseMenu();
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400); await Render(main);
            Check(main.LightAccountTop.IsVisible && !main.LightAccountCompact.IsVisible && !main.MoreFunctions.IsVisible, "expanded Light places one avatar at top right without a duplicate settings button");
            main.LightAccountTop.AvatarButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Capture(main.ChatSurface, Path.Combine(output, "light-top-avatar.png"));
            main.LightAccountTop.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render(main);
            Check(main.MoreFunctionsMenu.IsOpen && main.MoreFunctionsMenu.PlacementTarget == main.LightAccountTop.AvatarButton, "Light avatar opens the existing settings actions"); main.MoreFunctionsMenu.IsOpen = false;
            main.Request.Text = "Light 独立草稿"; main.SelectAgentVariant(AgentVariant.Pro, false); await Render(main);
            Check(main.Request.Text == "Pro 独立草稿" && main.ChatHistory.Any(message => message.Text.Contains("Python 源码已返回")), "Pro restores selected session across mode round trip");
            main.Width = 620; main.Height = 460; await Render(main);
            CheckToolbarAlignment(main, "narrow");
            Check(!main.ProSidebar.IsVisible && main.LightAccountTop.IsVisible && !main.MoreFunctions.IsVisible && main.AttachFiles.IsVisible, "narrow Pro keeps the top-right account menu and attachment action");
            Check(main.MarkToggle.IsVisible && !main.MarkToggle.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.MarkToggle.RenderSize))
                .IntersectsWith(main.AttachFiles.TransformToAncestor(main.Composer).TransformBounds(new Rect(main.AttachFiles.RenderSize))),
                "narrow Pro preserves distinct Aurora mark and attachment targets");
            var send = main.ProSend.TransformToAncestor(main.WindowClientArea).TransformBounds(new Rect(main.ProSend.RenderSize));
            Check(new Rect(main.WindowClientArea.RenderSize).Contains(send), "small native window retains send control inside client area");
            Capture(main.WindowClientArea, Path.Combine(output, "projects-narrow.png"));
            hub.Select(sibling.Definition.Id); await Render(main);
            var pending = main.RunRequestAsync("退出时停止当前会话"); await planners[sibling.Definition.Id].Started.Task;
            await Render(main);
            Check(main.ProStopGlyph.IsVisible && !main.ProSendArrow.IsVisible && System.Windows.Automation.AutomationProperties.GetName(main.ProSend) == "停止",
                "running conversation switches the accent-colored control to its stop square");
            Capture(main.Composer, Path.Combine(output, "composer-stop-blue.png"));
            main.Request.Text = "停止后保留的草稿";
            main.ProSend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await pending; await Render(main);
            Check(!sibling.IsBusy && main.Request.Text == "停止后保留的草稿" && main.ProSendArrow.IsVisible && !main.ProStopGlyph.IsVisible,
                $"stop control cancels its selected conversation, retains the draft and restores the send arrow (busy={sibling.IsBusy}, draft={main.Request.Text}, arrow={main.ProSendArrow.IsVisible}, stop={main.ProStopGlyph.IsVisible})");
            Capture(main.Composer, Path.Combine(output, "composer-send-blue.png"));
            pending = main.RunRequestAsync("退出时停止当前会话"); await Render(main);
            var exitBlank = hub.NewChat(first.Project.Id); await Render(main);
            var closed = new TaskCompletionSource(); main.Closed += (_, _) => closed.TrySetResult(); main.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5)); await pending;
            Check(!sibling.IsBusy, "explicit application close waits for all session cancellation before disposing services");
            Check(!new ProjectConversationStore(AgentModePaths.DataRoot(data, AgentVariant.Pro)).Chats.Any(chat => chat.Id == exitBlank.Definition.Id), "application exit unregisters its empty placeholder without deleting real conversation history");
        }
        catch (Exception error) { exit = 1; checks.Add(error.ToString()); }
        finally
        {
            File.WriteAllText(Path.Combine(output, "project-checks.json"), JsonSerializer.Serialize(new { passed = exit == 0, checks }, new JsonSerializerOptions { WriteIndented = true }));
            await hub.StopAsync(); main.Close(); Application.Current.Shutdown(exit);
        }
        void CheckToolbarAlignment(MainWindow window, string size)
        {
            var controls = new FrameworkElement[] { window.MarkToggle, window.AttachFiles, window.OneClickApproval, window.ProSend };
            var centers = controls.Select(control => control.TransformToAncestor(window.Composer).Transform(new Point(control.ActualWidth / 2, control.ActualHeight / 2)).Y).ToArray();
            Check(centers.Max() - centers.Min() <= 0.5, $"{size} Pro toolbar controls share one horizontal center line ({string.Join(",", centers.Select(value => value.ToString("F2")))})");
            var icons = new FrameworkElement[] { window.AgentMark, (FrameworkElement)window.AttachFiles.Content, (FrameworkElement)window.ProSend.Content };
            var iconCenters = icons.Select(icon => icon.TransformToAncestor(window.Composer).Transform(new Point(icon.ActualWidth / 2, icon.ActualHeight / 2)).Y).Append(centers[2]).ToArray();
            Check(iconCenters.Max() - iconCenters.Min() <= 0.5, $"{size} Pro toolbar vector icons and approval surface are visually centered on the same line");
            Capture(window.Composer, Path.Combine(output, $"toolbar-aligned-{size}.png"));
        }
    }
    private static async Task Render(MainWindow main)
    { await Task.Delay(100); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void Capture(FrameworkElement control, string path)
    {
        control.UpdateLayout(); var image = new RenderTargetBitmap((int)Math.Ceiling(control.ActualWidth), (int)Math.Ceiling(control.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual(); using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new VisualBrush(control), null, new Rect(control.RenderSize));
        image.Render(visual); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file);
    }
    private sealed class NoExternal : IExternalActions
    { public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No desktop operations in project probe."); }
    private sealed class WaitingPlanner : IPlanner
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<string> Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { Started.TrySetResult(); return new(await Complete.Task.WaitAsync(cancellation), []); }
    }
}
