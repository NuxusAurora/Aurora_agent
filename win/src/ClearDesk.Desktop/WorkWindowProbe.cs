using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aurora.Work;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class WorkWindowProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>();
        void Check(bool valid, string label) { if (!valid) throw new InvalidOperationException(label); checks.Add(label); }
        WorkWindow? window = null;
        try
        {
            var work = new WorkWorkspace(Path.Combine(output, "data")); work.Bind(Guid.NewGuid().ToString("N"), "制作季度报告");
            work.Define(OfficeJson.Write(new WorkDefinition("季度报告", ["制作成果", "检查交付"], [
                new("报告", "docx", ["季度报告"]), new("数据", "xlsx", ["月份"]), new("演示", "pptx", ["季度报告"])])));
            var doc = OfficeJson.Write(new OfficeSpec("季度报告", Blocks: [new("paragraph", "销售额合计3000元。")]));
            var sheet = "{\"title\":\"数据\",\"sheets\":[{\"name\":\"数据\",\"rows\":[[\"月份\",\"销售额\"],[\"一月\",1200],[\"二月\",1800]],\"cells\":[{\"address\":\"B4\",\"formula\":\"SUM(B2:B3)\"}]}]}";
            var slide = OfficeJson.Write(new OfficeSpec("季度报告", Slides: [new("季度报告", ["销售额合计3000元", "数据为本地验收样本"])]));
            foreach (var (name, file, json) in new[] { ("报告", "report.docx", doc), ("数据", "data.xlsx", sheet), ("演示", "deck.pptx", slide) })
                work.Produce(name, file, json, null, default);
            foreach (var artifact in work.Snapshot!.Artifacts) work.Review(artifact.Id, default);
            work.Stage(0, "done", "三种文件已生成并读回"); work.Stage(1, "done", "内容与公式已核对"); work.SetStatus("completed");
            var commanded = ""; var exported = false;
            window = new(work, (id, path, token) => { work.Export(id, path, token); exported = true; return Task.CompletedTask; },
                command => { commanded = command; return Task.CompletedTask; });
            window.Show(); await Task.Delay(300); window.UpdateLayout();
            var sizePreferences = new WindowSizePreferences(Path.Combine(output, "data"), "work-results");
            window.BindSize(sizePreferences); await Task.Delay(100);
            var defaultSize = sizePreferences.For(SystemParameters.WorkArea, window.MinWidth, window.MinHeight);
            Check(Math.Abs(window.Width - SystemParameters.WorkArea.Width) < 1 && Math.Abs(window.Height - SystemParameters.WorkArea.Height) < 1, "results window defaults to full work area");
            Check(window.Artifacts.Items.Count == 3 && window.Stages.Items.Count == 2 && window.TaskState.Text == "已完成", "actual WPF lists three files and real stages");
            Check(!window.Open.IsEnabled && !window.Preview.IsEnabled && !window.Save.IsEnabled, "no selection disables result operations");
            window.Artifacts.SelectedIndex = 0;
            Check(window.Open.IsEnabled && window.Preview.IsEnabled && window.Save.IsEnabled, "observed artifact selection enables operations");
            Capture(window, Path.Combine(output, "work-results.png"));
            window.Width = 620; window.Height = 460; await Task.Delay(150); window.UpdateLayout(); Capture(window, Path.Combine(output, "work-results-small.png"));
            var rootPanel = (FrameworkElement)window.Content;
            Check(window.Save.TranslatePoint(new Point(0, window.Save.ActualHeight), rootPanel).Y <= rootPanel.ActualHeight + 1, "small window retains complete footer buttons");
            Check(window.ActualWidth <= SystemParameters.WorkArea.Width && window.ActualHeight <= SystemParameters.WorkArea.Height, "work window fits current DPI work area");
            var commandButton = Descendants(window).OfType<Button>().Single(b => b.Content?.ToString() == "暂停");
            commandButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(commanded == "暂停任务", "pause button calls explicit task command");
            window.Preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(800);
            var preview = Application.Current.Windows.Cast<Window>().Single(w => w.Owner == window);
            Check(preview.Title.Contains("内容预览"), "actual preview window opens from verified artifact");
            Capture(preview, Path.Combine(output, "content-preview.png")); preview.Close();
            var id = work.Snapshot!.Artifacts[0].Id;
            work.Export(id, Path.Combine(output, "saved.docx"), default);
            Check(File.Exists(Path.Combine(output, "saved.docx")) && OfficeEngine.Hash(Path.Combine(output, "saved.docx")) == work.Snapshot.Artifacts[0].Sha256, "result save action writes exact original bytes");
            _ = exported;
            window.Close(); window = null;
            Check(!Application.Current.Windows.Cast<Window>().Any(), "close disposes all result and preview windows");
            Check(Math.Abs(new WindowSizePreferences(Path.Combine(output, "data"), "work-results").For(SystemParameters.WorkArea, 560, 400).Width - 620) < 1, "user result window size survives restart");
            await CheckProSize(output, work, Check);
            File.WriteAllText(Path.Combine(output, "work-ui.json"), JsonSerializer.Serialize(new { passed = true, checks }));
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "failure.txt"), error.ToString()); Environment.ExitCode = 1; }
        finally { window?.Close(); Application.Current.Shutdown(Environment.ExitCode); }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static async Task CheckProSize(string output, WorkWorkspace work, Action<bool, string> check)
    {
        var journalRoot = Path.Combine(output, "task-journal");
        var journal = new TaskJournal(journalRoot);
        var draft = journal.StartDraft();
        check(File.Exists(Path.Combine(journalRoot, "tasks", "checkpoints.json")) && journal.Current?.Id == draft.Id && draft.Status == "draft",
            "new-task intent immediately persists a real draft task identity");
        var activated = journal.Start("整理真实桌面");
        check(activated.Id == draft.Id && activated.Request == "整理真实桌面" && activated.Status == "running",
            "first submission activates the persisted draft instead of creating another task");
        var nextDraft = journal.StartDraft();
        check(nextDraft.Id != draft.Id && journal.Current?.Id == nextDraft.Id,
            "another new-task action preserves the previous task and creates a distinct identity");
        check(journal.StartDraft().Id == nextDraft.Id, "repeated clicks reuse the untouched draft instead of accumulating empty tasks");
        var failedJournalRoot = Path.Combine(output, "task-journal-failure");
        var failedJournal = new TaskJournal(failedJournalRoot, _ => false);
        try { failedJournal.StartDraft(); check(false, "failed draft persistence is rejected"); }
        catch (IOException) { check(failedJournal.Current is null && !File.Exists(Path.Combine(failedJournalRoot, "tasks", "checkpoints.json")),
            "failed draft persistence leaves no in-memory or on-disk fake task"); }
        var area = SystemParameters.WorkArea; var screen = new ClearDesk.Core.ScreenArea(area.Left, area.Top, area.Width, area.Height);
        var layer = new DesktopLayer(); using var host = new WidgetHost(new TestMusicViewSource(), layer);
        var data = Path.Combine(output, "pro-data");
        var variants = new AgentVariantPreferences(data);
        var planner = new NoPlanner();
        var main = new MainWindow(new ClearDesk.Core.DesktopController(new(1, 0, []), screen, new StateStore(data, screen), host, new NoExternal()), host, planner, screen, "", variants);
        // These fixtures are driven programmatically, not by the user's keyboard.
        main.PreviewTextInput += (_, e) => e.Handled = true;
        main.PreviewKeyDown += (_, e) => e.Handled = true;
        try
        {
            main.BindProWindowSize(new(data, "pro-chat"));
            main.BindWindowPin(new(data));
            var personalization = new PersonalizationPreferences(data);
            main.BindPersonalization(personalization, "jacky");
            check(main.UserDisplayName == "jacky", "public login name is default user display name");
            main.BindWorkFiles(work, (id, path, token) => { work.Export(id, path, token); return Task.CompletedTask; });
            main.Show(); layer.AttachStandalone(main, main.Left, main.Top, main.PresentedHeight);
            main.BindSurfaceResize((width, height, x, y) => layer.ResizeSurface(main, width, height, x, y));
            main.BindVariantHost(standalone => layer.SetStandalone(main, standalone));
            using var tray = new TrayIconHost(main, () => main.Close());
            main.BindInputReveal(height =>
            {
                if (main.PresentedWidth > main.Width || height > main.Height)
                    File.WriteAllText(Path.Combine(output, "invalid-bounds.json"), JsonSerializer.Serialize(new { presented_width = main.PresentedWidth, width = main.Width, height, allocation = main.Height, variant = main.SelectedVariant }));
                layer.Reveal(main, height, main.PresentedWidth);
            });
            var originalLightBounds = layer.SurfaceViewportBounds(main) ?? throw new InvalidOperationException("Light 初始窗口位置不可见");
            var originalLightHeight = main.PresentedHeight;
            check(main.ShowInTaskbar && DesktopLayer.VerifyStandalone(main), "Light starts as an ordinary taskbar window");
            main.WindowState = WindowState.Minimized; await Task.Delay(100);
            check(DesktopLayer.IsIconic(new System.Windows.Interop.WindowInteropHelper(main).Handle), "ordinary Light can minimize");
            main.WindowState = WindowState.Normal; await Task.Delay(100);
            check(DesktopLayer.VerifyStandalone(main), "ordinary Light restores from minimization");
            var ordinaryParent = DesktopLayer.GetParent(new System.Windows.Interop.WindowInteropHelper(main).Handle);
            main.PinWindow.IsChecked = true;
            main.PinWindow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(main.Topmost && (DesktopLayer.GetStyle(new System.Windows.Interop.WindowInteropHelper(main).Handle, -20).ToInt64() & 8) != 0 &&
                new WindowPinPreferences(data).IsPinned, "Light pinning updates real native z-order and persists");
            await main.RunRequestAsync("查看季度报告成果");
            main.Request.Text = "保留这份草稿";
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(350);
            main.ProVariant.IsChecked = true; await WaitForVariantSizeAsync(main);
            var defaultSize = new WindowSizePreferences(data, "pro-chat").For(area);
            check(main.SelectedVariant == AgentVariant.Pro && main.HistoryExpanded && Math.Abs(main.Width - area.Width) < 1 && Math.Abs(main.PresentedHeight - main.WindowClientArea.ActualHeight) < 1,
                $"clicking Pro changes icon and expands full desktop work area: size=({main.Width},{main.PresentedHeight}), expected=({area.Width},{area.Height}), phase={main.VariantSizePhase}");
            check(main.UpperRightRay.Visibility == Visibility.Visible && main.ProResizeGrip.Visibility == Visibility.Collapsed && main.Request.Text == "保留这份草稿",
                $"expanded Pro retains icon, resize handle and draft: ray={main.UpperRightRay.Visibility}, grip={main.ProResizeGrip.Visibility}, draft={main.Request.Text}");
            check(layer.IsStandalone(main), "Pro expansion switches the host to standalone mode");
            check(DesktopLayer.VerifyStandalone(main), "Pro expansion becomes an independent native window: " + DesktopLayer.StandaloneDiagnostic(main));
            var proStyle = DesktopLayer.GetStyle(new System.Windows.Interop.WindowInteropHelper(main).Handle, -16).ToInt64();
            check((proStyle & 0x00CF0000L) == 0x00CF0000L && main.WindowStyle == WindowStyle.SingleBorderWindow && main.ResizeMode == ResizeMode.CanResize,
                "Pro has the native Windows caption, minimize/maximize/close system menu and resizable frame");
            check(main.Topmost && main.PinWindow.IsChecked, "pinning remains active when switching to Pro");
            await Task.Delay(100);
            Capture(main, Path.Combine(output, "pro-windows-frame.png"), true);
            var beforeMinimize = ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle);
            using var minimizeTrace = new NativeBoundsTrace(main);
            SendMessage(new System.Windows.Interop.WindowInteropHelper(main).Handle, 0x0112, new IntPtr(0xF020), IntPtr.Zero);
            await Task.Delay(100);
            check(DesktopLayer.IsIconic(new System.Windows.Interop.WindowInteropHelper(main).Handle), "native Pro minimizes normally");
            minimizeTrace.Save(Path.Combine(output, "pro-minimize-bounds.json"));
            check(minimizeTrace.Bounds.All(bounds => bounds == beforeMinimize), "native minimize never resizes visible Pro into a narrow strip");
            minimizeTrace.Dispose();
            main.WindowState = WindowState.Normal; await Task.Delay(100);
            main.WindowState = WindowState.Maximized; await Task.Delay(100);
            check(DesktopLayer.IsZoomed(new System.Windows.Interop.WindowInteropHelper(main).Handle) &&
                Math.Abs(main.PresentedHeight - main.WindowClientArea.ActualHeight) < 1, "native Pro maximizes with client-area layout");
            var sendBounds = main.ProSend.TransformToAncestor(main.WindowClientArea).TransformBounds(new System.Windows.Rect(main.ProSend.RenderSize));
            check(new System.Windows.Rect(main.WindowClientArea.RenderSize).Contains(sendBounds), "maximized Pro keeps the send action inside its client area");
            main.WindowState = WindowState.Normal; await Task.Delay(100);
            main.MoreFunctions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            check(main.MoreFunctionsMenu.IsOpen && main.PinWindow.IsCheckable && main.PinWindow.Header.ToString() == "✓ 窗口置顶",
                "more functions exposes the checked window-pinning action");
            var menuSurface = (FrameworkElement)VisualTreeHelper.GetChild(main.MoreFunctionsMenu, 0);
            menuSurface.UpdateLayout();
            var menuImage = new RenderTargetBitmap((int)Math.Ceiling(menuSurface.ActualWidth), (int)Math.Ceiling(menuSurface.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            menuImage.Render(menuSurface);
            var menuEncoder = new PngBitmapEncoder(); menuEncoder.Frames.Add(BitmapFrame.Create(menuImage));
            using (var menuFile = File.Create(Path.Combine(output, "window-pin-menu.png"))) menuEncoder.Save(menuFile);
            main.MoreFunctionsMenu.IsOpen = false;
            check(DesktopLayer.GetParent(new System.Windows.Interop.WindowInteropHelper(main).Handle) == ordinaryParent,
                "Light-to-Pro preserves the ordinary native parent");
            check(layer.VisibleBounds(main) is null, "standalone Pro does not reserve desktop space needed by the dock");
            Exception? personalizationError = null;
            _ = main.Dispatcher.BeginInvoke(new Action(async () =>
            {
                var dialog = Application.Current.Windows.OfType<PersonalizationWindow>().Single();
                try
                {
                    check(dialog.Colors.Children.Count == 8 && dialog.LoginLabel.Text.Contains("jacky"), "personalization exposes nickname and eight basic colors with fixed login name");
                    dialog.Nickname.Text = "Jacky"; ((RadioButton)dialog.Colors.Children[1]).IsChecked = true;
                    await Task.Delay(200); Capture(dialog, Path.Combine(output, "personalization.png"));
                    dialog.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (Exception error) { personalizationError = error; dialog.Close(); }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            main.PersonalizationSettings.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (personalizationError is not null) throw personalizationError;
            await Task.Delay(100);
            check(main.UserDisplayName == "Jacky" && personalization.NameFor("jacky") == "Jacky" && new PersonalizationPreferences(data).For("jacky").Color == "#3B82F6", "nickname and color save independently of login and survive reload");
            check(((SolidColorBrush)main.TopFoot.Fill).Color == (Color)ColorConverter.ConvertFromString("#3B82F6") && main.UserBubbleBrush == main.TopFoot.Fill, "theme updates actual logo path and user bubble from same preference");
            check(main.UserBubbleInk == Brushes.White, "colored user bubble uses white text as requested");
            await main.RunRequestAsync("核对三种成果");
            check(main.ChatHistory.Last(m => m.IsUserMessage).Speaker == "Jacky", "new user message records current nickname with explicit user role");
            main.Request.Text = "保留这份草稿";
            await Task.Delay(250);
            Capture(main, Path.Combine(output, "pro-chat.png"));
            check(main.ProSidebar.Visibility == Visibility.Visible && main.ProjectMore.Opacity == 0 && !main.ProjectMore.IsHitTestVisible, "Codex-style sidebar hides project actions at rest");
            check(main.ProTaskLabel.Text == "季度报告" && main.ProTaskMeta.Text == "已完成 · 3 个成果", "Pro sidebar shows current task phase and result count without task history");
            var newTask = Descendants(main).OfType<Button>().Single(button => button.Content?.ToString() == "＋  新任务");
            newTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            check(main.ChatHistory.Count == 0 && main.Request.Text.Length == 0 && planner.BeginTaskCount == 1,
                "left new-task action clears the previous transcript and requests a real new task");
            check(main.ProConversationTitle.Text == "新任务" && main.ProTaskLabel.Text == "任务与成果" && main.ProTaskMeta.Text == "待开始",
                "left new-task action opens an empty pending task surface");
            await main.RunRequestAsync("创建新的任务");
            check(planner.Requests.Last() == "创建新的任务" && planner.BeginTaskCount == 1,
                "first submission after left new-task action starts with the new request");
            main.Request.Text = "保留这份草稿";
            main.ProjectMore.Focus(); await Task.Delay(100);
            check(main.ProjectMore.Opacity == 1 && main.ProjectAdd.IsHitTestVisible, "project row keyboard focus reveals accessible actions");
            Capture(main, Path.Combine(output, "pro-project-actions.png"));
            main.ProjectAdd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            check(main.CreateProjectOverlay.IsVisible && main.NewProjectFolder.IsKeyboardFocused && main.NewProjectName.IsReadOnly,
                "project add opens the focused create-project dialog");
            check(main.NewProjectFolder.Text == MainWindow.DefaultProjectFolder,
                "create-project dialog defaults to Documents/Aurora/workspace1");
            Capture(main, Path.Combine(output, "pro-create-project.png"));
            var createdProject = Path.Combine(output, "created-project");
            main.NewProjectFolder.Text = createdProject;
            Descendants(main.CreateProjectOverlay).OfType<Button>().Single(button => button.Content?.ToString() == "创建项目")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(Directory.Exists(createdProject) && main.ProjectNameText.Text == "created-project" && !main.CreateProjectOverlay.IsVisible,
                "confirming create-project creates the selected directory before updating the project UI");
            main.ProjectMore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            check(main.ProjectActionsMenu.IsOpen && main.ProjectActionsMenu.Items.OfType<MenuItem>().Count() == 5, "project more action opens real current-task commands");
            main.ProjectActionsMenu.IsOpen = false;
            main.Request.Focus();
            check(main.Request.AcceptsReturn && main.ProSend.Visibility == Visibility.Visible && main.ComposerToolbar.Height.Value == 36, "Pro uses multiline composer with send action");
            using (var wideLightTrace = new NativeBoundsTrace(main))
            {
                main.LightVariant.IsChecked = true;
                wideLightTrace.CheckLight(main, output, "wide-pro-light", check);
            }
            main.ProVariant.IsChecked = true; await Task.Delay(100);
            main.ProjectEntries.Visibility = Visibility.Collapsed;
            main.ProjectEntries.Visibility = Visibility.Visible;
            var width = Math.Min(screen.Width, 680); var height = Math.Min(screen.Height, 560);
            main.Width = width; main.Height = height; await Task.Delay(100);
            SendMessage(new System.Windows.Interop.WindowInteropHelper(main).Handle, 0x0232, IntPtr.Zero, IntPtr.Zero);
            check(Math.Abs(main.Width - width) < 1 && Math.Abs(main.PresentedHeight - main.WindowClientArea.ActualHeight) < 1,
                "native Pro resizing updates client layout without custom size animation");
            check(Math.Abs(new WindowSizePreferences(data, "pro-chat").For(area).Width - width) < 1, "Pro resized dimensions persist independently of results window");
            check(layer.IsStandalone(main) && DesktopLayer.VerifyStandalone(main), "resized Pro remains an independent native window"); Capture(main, Path.Combine(output, "pro-resized.png"));
            var resizedProBounds = ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle)
                ?? throw new InvalidOperationException("Pro 原生窗口位置不可读");
            check(main.ProSidebar.Visibility == Visibility.Collapsed, "narrow Pro hides sidebar and retains composer space");
            var switchToLight = System.Diagnostics.Stopwatch.StartNew();
            using var lightTrace = new NativeBoundsTrace(main);
            main.LightVariant.IsChecked = true;
            lightTrace.CheckLight(main, output, "pro-light", check);
            lightTrace.Dispose();
            check(main.SelectedVariant == AgentVariant.Light && !main.IsVariantSizeTransitioning &&
                main.WindowStyle == WindowStyle.None && main.Width == 360 && switchToLight.ElapsedMilliseconds < 500,
                "Light opens immediately without window morphing, handoff or custom resize");
            await WaitForVariantSizeAsync(main);
            check(main.Width == 360 && main.PresentedHeight == originalLightHeight && main.ProResizeGrip.Visibility == Visibility.Collapsed && main.Request.Text == "保留这份草稿", "Light restores compact window and keeps draft");
            check(layer.IsStandalone(main) && DesktopLayer.VerifyStandalone(main), "Light remains an ordinary native window after flattening and shortening");
            check(main.Topmost && main.PinWindow.IsChecked, "pinning remains active when returning to Light");
            check(DesktopLayer.GetParent(new System.Windows.Interop.WindowInteropHelper(main).Handle) == ordinaryParent,
                "Pro-to-Light preserves the ordinary native parent");
            var restoredLightBounds = layer.SurfaceViewportBounds(main);
            check(restoredLightBounds == originalLightBounds,
                $"Light returns to its exact original desktop anchor: original={originalLightBounds}, restored={restoredLightBounds}, logical=({main.Left},{main.Top})");
            main.PinWindow.IsChecked = false;
            main.PinWindow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(!main.Topmost && (DesktopLayer.GetStyle(new System.Windows.Interop.WindowInteropHelper(main).Handle, -20).ToInt64() & 8) == 0 &&
                !new WindowPinPreferences(data).IsPinned, "unpinning restores normal native z-order and persists");
            var switchToPro = System.Diagnostics.Stopwatch.StartNew();
            main.ProVariant.IsChecked = true;
            check(main.SelectedVariant == AgentVariant.Pro && !main.IsVariantSizeTransitioning && main.WindowStyle == WindowStyle.SingleBorderWindow && layer.IsStandalone(main) && switchToPro.ElapsedMilliseconds < 500,
                "Pro opens immediately with native Windows chrome and the same ordinary native host");
            await WaitForVariantSizeAsync(main);
            var restoredProBounds = ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle);
            check(Math.Abs(main.Width - width) < 1 && Math.Abs(main.PresentedHeight - main.WindowClientArea.ActualHeight) < 1 && layer.IsStandalone(main) &&
                restoredProBounds == resizedProBounds,
                $"returning to Pro animates to its saved independent size and screen anchor: original={resizedProBounds}, restored={restoredProBounds}, logical=({main.Left},{main.Top})");
            main.PinWindow.IsChecked = true;
            main.PinWindow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            using (var closeTrace = new NativeBoundsTrace(main))
            {
                SendMessage(new System.Windows.Interop.WindowInteropHelper(main).Handle, 0x0112, new IntPtr(0xF060), IntPtr.Zero);
                closeTrace.Save(Path.Combine(output, "close-pro-tray-bounds.json"));
                check(!main.IsVisible && !DesktopLayer.IsWindowVisible(new System.Windows.Interop.WindowInteropHelper(main).Handle) && tray.IsVisible &&
                    main.SelectedVariant == AgentVariant.Pro && ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle) == resizedProBounds &&
                    main.Request.Text == "保留这份草稿" && new AgentVariantPreferences(data).Current == AgentVariant.Pro,
                    "native close hides Pro to a live tray without shrinking, changing mode or losing draft");
                check(closeTrace.Bounds.All(bounds => bounds == resizedProBounds), "native close never resizes Pro before hiding to tray");
            }
            tray.ShowWindow(); await Task.Delay(100);
            check(main.IsVisible && DesktopLayer.VerifyStandalone(main) && main.SelectedVariant == AgentVariant.Pro && main.Topmost &&
                (DesktopLayer.GetStyle(new System.Windows.Interop.WindowInteropHelper(main).Handle, -20).ToInt64() & 8) != 0 &&
                ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle) == resizedProBounds,
                "tray show restores the same Pro window, native pinning and screen anchor");
            main.PinWindow.IsChecked = false;
            main.PinWindow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            main.ProExit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(main.SelectedVariant == AgentVariant.Light && !main.IsVariantSizeTransitioning, "legacy close action also returns immediately to Light");
            await WaitForVariantSizeAsync(main);
            check(main.Width == 360 && main.PresentedHeight == originalLightHeight && layer.IsStandalone(main) && layer.SurfaceViewportBounds(main) == originalLightBounds,
                "exiting Pro returns to the correctly anchored Light window instead of closing Aurora");
            main.ProVariant.IsChecked = true;
            main.WindowState = WindowState.Maximized; await Task.Delay(100);
            using (var maximizedTrace = new NativeBoundsTrace(main))
            {
                main.LightVariant.IsChecked = true;
                maximizedTrace.CheckLight(main, output, "maximized-pro-light", check);
            }
            check(main.WindowState == WindowState.Normal && main.Width == 360 && main.WindowStyle == WindowStyle.None,
                "closing maximized Pro restores a normal compact Light window");
            main.ProVariant.IsChecked = true; await Task.Delay(100);
            check(main.WindowState == WindowState.Maximized && DesktopLayer.IsZoomed(new System.Windows.Interop.WindowInteropHelper(main).Handle) &&
                Math.Abs(main.PresentedHeight - main.WindowClientArea.ActualHeight) < 1, "reopening Pro restores its native maximized state and client layout");
            SystemCommands.CloseWindow(main); await Task.Delay(100);
            check(!main.IsVisible && tray.IsVisible && main.WindowState == WindowState.Maximized && main.SelectedVariant == AgentVariant.Pro,
                "maximized Pro closes to tray without restoring or shrinking first");
            tray.ShowWindow(); await Task.Delay(100);
            check(main.IsVisible && main.WindowState == WindowState.Maximized && DesktopLayer.IsZoomed(new System.Windows.Interop.WindowInteropHelper(main).Handle),
                "tray restoration preserves maximized Pro");
            main.LightVariant.IsChecked = true;
            var invalidPinRoot = Path.Combine(output, "pin-not-directory");
            File.WriteAllText(invalidPinRoot, "fixture");
            var invalidPin = new WindowPinPreferences(invalidPinRoot);
            main.BindWindowPin(invalidPin);
            main.PinWindow.IsChecked = true;
            main.PinWindow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(!main.Topmost && !main.PinWindow.IsChecked && !invalidPin.IsPinned,
                "a failed pin preference save preserves the previous native and menu state");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SystemCommands.CloseWindow(main); await Task.Delay(400);
            check(!main.IsVisible && tray.IsVisible && main.SelectedVariant == AgentVariant.Light && main.ChatBoundsMotionClean,
                "Light can hide to tray during content animation without resurfacing or invalidating its clip");
            tray.ShowWindow(); await Task.Delay(100);
            check(main.IsVisible && DesktopLayer.VerifyStandalone(main), "tray also restores the existing Light window");
            var closed = false;
            main.Closed += (_, _) => closed = true;
            tray.ShowWindow();
            tray.ExitApplication(); await Task.Delay(100);
            check(closed && !main.IsVisible && !tray.IsVisible,
                "explicit tray exit closes the window, disposes the icon and prevents queued restore from reviving it");
        }
        finally { main.Close(); }
    }
    private static async Task WaitForVariantSizeAsync(MainWindow main)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (main.IsVariantSizeTransitioning && timeout.Elapsed < TimeSpan.FromSeconds(3)) await Task.Delay(25);
    }
    private sealed class NativeBoundsTrace : IDisposable
    {
        private readonly System.Windows.Interop.HwndSource _source;
        private readonly List<object> _events = [];
        private bool _disposed;
        internal List<IconRect> Bounds { get; } = [];
        internal NativeBoundsTrace(MainWindow main)
        {
            _source = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(main).Handle)!;
            _source.AddHook(Observe);
        }
        private IntPtr Observe(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0047 && ShellDesktopIcons.Bounds(hwnd) is { } bounds)
            {
                var minimized = DesktopLayer.IsIconic(hwnd);
                _events.Add(new { bounds, minimized, visible = DesktopLayer.IsWindowVisible(hwnd) });
                if (!minimized && DesktopLayer.IsWindowVisible(hwnd)) Bounds.Add(bounds);
            }
            return IntPtr.Zero;
        }
        internal void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(_events));
        internal void CheckLight(MainWindow main, string output, string label, Action<bool, string> check)
        {
            Save(Path.Combine(output, label + "-bounds.json"));
            var final = ShellDesktopIcons.Bounds(new System.Windows.Interop.WindowInteropHelper(main).Handle)
                ?? throw new InvalidOperationException("Light 原生窗口位置不可读");
            check(Bounds.Count > 0 && Bounds.All(bounds => bounds.Width > final.Width || bounds == final),
                label + ": no narrow allocation at the old Pro height or left anchor");
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _source.RemoveHook(Observe);
        }
    }
    private sealed class NoExternal : ClearDesk.Core.IExternalActions
    {
        public Task<string> ExecuteAsync(ClearDesk.Core.DesktopAction action, ClearDesk.Core.DesktopState state, ClearDesk.Core.ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No desktop actions in size probe.");
    }
    private sealed class NoPlanner : ClearDesk.Core.IPlanner
    {
        public List<string> Requests { get; } = [];
        public int BeginTaskCount { get; private set; }
        public Task<ClearDesk.Core.ActionPlan> PlanAsync(string text, ClearDesk.Core.DesktopState state, ClearDesk.Core.ScreenArea screen, CancellationToken cancellation)
        { Requests.Add(text); return Task.FromResult(new ClearDesk.Core.ActionPlan("报告、数据表和演示稿已生成，内容已核对。", [])); }
        public void BeginTask() => BeginTaskCount++;
    }
    internal static void Capture(Window window, string path, bool nativeFrame = false)
    {
        if (window is MainWindow main && !nativeFrame)
        {
            var panel = new PngBitmapEncoder(); panel.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
            using var panelFile = File.Create(path); panel.Save(panelFile); return;
        }
        if (window is PersonalizationWindow)
        {
            var content = (FrameworkElement)window.Content; content.UpdateLayout();
            var render = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                var bounds = new System.Windows.Rect(0, 0, content.ActualWidth, content.ActualHeight);
                drawing.DrawRectangle(window.Background, null, bounds);
                drawing.DrawRectangle(new VisualBrush(content), null, bounds);
            }
            render.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(render));
            using var outputFile = File.Create(path); encoder.Save(outputFile); return;
        }
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        GetWindowRect(handle, out var rect); var screen = GetDC(IntPtr.Zero); var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, rect.Right - rect.Left, rect.Bottom - rect.Top); var previous = IntPtr.Zero;
        try
        {
            previous = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top, screen, rect.Left, rect.Top, 0x40CC0020)) throw new IOException("窗口截图失败。");
            var image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file);
        }
        finally { if (previous != IntPtr.Zero) SelectObject(memory, previous); DeleteObject(bitmap); DeleteDC(memory); ReleaseDC(IntPtr.Zero, screen); }
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr handle, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr resource);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sx, int sy, int operation);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr resource);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
