using System.IO;
using System.Threading;
using System.Windows;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class App : Application
{
    private Mutex? _instance;
    private WidgetHost? _host;
    private MusicSource? _music;
    private DesktopLookService? _looks;
    private System.Net.Http.HttpClient? _gatewayHttp;
    private System.Net.Http.HttpClient? _updateHttp;
    private readonly ClientVersionReporter _versionReporter = new(ClientUpdates.CurrentVersion);
    private BrowserTools? _browserTools;
    private readonly Dictionary<AgentVariant, Aurora.Tools.NativeToolRuntime> _modeTools = [];
    private ProjectConversationHub? _projectConversations;
    private readonly SemaphoreSlim _conversationTools = new(1);
    private readonly SemaphoreSlim _approvalQueue = new(1);
    private ToolApprovalWindow? _toolApproval;
    private Aurora.Tools.ToolApprovalPolicy? _toolApprovalPolicy;
    private Aurora.Recovery.RecoveryJournal? _recovery;
    private TrayIconHost? _tray;
    internal static string[] ToolProtectedRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "src", "ClearDesk.Desktop", "ClearDesk.Desktop.csproj")))
                { roots.Add(folder.FullName); break; }
        return [.. roots];
    }
    private async Task<bool> ApproveToolAsync(Aurora.Tools.ToolApproval approval, CancellationToken cancellation)
    {
        await _approvalQueue.WaitAsync(cancellation);
        try
        {
            var dialog = await Dispatcher.InvokeAsync(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                var window = new ToolApprovalWindow(approval, cancellation);
                if (approval.Context is { } id && _projectConversations is { } hub)
                {
                    var session = hub.Get(id);
                    window.Title = "Aurora · " + session.Project.Name + " / " + session.Definition.Title;
                }
                _toolApproval = window; window.Show(); return window;
            });
            try { return await dialog.Result; }
            finally { await Dispatcher.InvokeAsync(() => { if (ReferenceEquals(_toolApproval, dialog)) _toolApproval = null; }); }
        }
        finally { _approvalQueue.Release(); }
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--task-duration-smoke", var durationOutput])
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = TaskDurationProbe.RunAsync(Path.GetFullPath(durationOutput)); return; }
        if (e.Args is ["--control-api-smoke", var apiOutput])
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ControlApiProbe.RunAsync(Path.GetFullPath(apiOutput)); return; }
        if (e.Args is ["--quick-update-smoke", var quickUpdateOutput])
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = QuickUpdateProbe.RunAsync(Path.GetFullPath(quickUpdateOutput)); return; }
        if (e.Args is ["--result-links-smoke", var linksOutput])
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ResultLinksProbe.RunAsync(Path.GetFullPath(linksOutput)); return; }
        if (e.Args is ["--mode-introduction-smoke", var introductionOutput])
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ModeIntroductionProbe.RunAsync(Path.GetFullPath(introductionOutput)); return; }
        if (e.Args is ["--recovery-restart" or "--app-restart", var previous] && int.TryParse(previous, out var previousId))
        {
            try { using var process = System.Diagnostics.Process.GetProcessById(previousId); if (!process.WaitForExit(60000)) { Shutdown(1); return; } }
            catch (ArgumentException) { }
        }
        if (e.Args is ["--native-tools-worker", var toolWorkspace, var owner] && int.TryParse(owner, out var ownerId))
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; IsolatedDesktopTools.Serve(Path.GetFullPath(toolWorkspace), ownerId); Shutdown(); return; }
        if (e.Args is ["--native-tools-fixture", var fixture]) { NativeToolsProbe.ShowFixture(Path.GetFullPath(fixture)); return; }
        if (e.Args is ["--agent-visual-fixture", var visualFixture]) { AgentInteractionProbe.ShowFixture(Path.GetFullPath(visualFixture)); return; }
        if (e.Args is ["--agent-interaction-smoke", var interactionOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = AgentInteractionProbe.RunAsync(Path.GetFullPath(interactionOutput)); return; }
        if (e.Args is ["--taskbar-smoke", var taskbarOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = TaskbarAvoidanceProbe.RunAsync(Path.GetFullPath(taskbarOutput)); return; }
        if (e.Args is ["--work-smoke", var workOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = WorkWindowProbe.RunAsync(Path.GetFullPath(workOutput)); return; }
        if (e.Args is ["--project-smoke", var projectOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ProjectConversationProbe.RunAsync(Path.GetFullPath(projectOutput)); return; }
        if (e.Args is ["--idle-hints-smoke", var idleOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = IdleHintProbe.RunAsync(Path.GetFullPath(idleOutput)); return; }
        if (e.Args is ["--more-functions-smoke" or "--update-smoke", var moreOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = MoreFunctionsProbe.RunAsync(Path.GetFullPath(moreOutput), e.Args[0] != "--update-smoke"); return; }
        if (e.Args is ["--approval-smoke", var approvalOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ToolApprovalProbe.RunAsync(Path.GetFullPath(approvalOutput)); return; }
        if (e.Args is ["--thinking-throttle-smoke", var throttleOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = ThinkingThrottleProbe.RunAsync(Path.GetFullPath(throttleOutput)); return; }
        if (e.Args is ["--streaming-steering-smoke", var streamingOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = StreamingSteeringProbe.RunAsync(Path.GetFullPath(streamingOutput)); return; }
        if (e.Args is ["--recovery-smoke", var recoveryOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = RecoveryProbe.RunAsync(Path.GetFullPath(recoveryOutput)); return; }
        if (e.Args is ["--native-tools-smoke", var toolOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = NativeToolsProbe.RunAsync(Path.GetFullPath(toolOutput)); return; }
        if (e.Args is ["--desktop-create-smoke", var createOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = DesktopCreationProbe.RunAsync(Path.GetFullPath(createOutput)); return; }
        if (e.Args is ["--desktop-organization-smoke", var organizationOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = DesktopOrganizationProbe.RunAsync(Path.GetFullPath(organizationOutput)); return; }
        var dockHitTest = e.Args.Length == 2 && e.Args[0] == "--dock-hit-smoke";
        var variantTest = e.Args.Length == 2 && e.Args[0] is "--variant-smoke" or "--light-mark-smoke";
        var modeTest = e.Args.Length == 2 && e.Args[0] == "--mode-smoke";
        var typingTest = e.Args.Length == 2 && e.Args[0] == "--typing-smoke";
        var startupTest = e.Args.Length == 2 && e.Args[0] == "--startup-smoke";
        var tokenReminderTest = e.Args.Length == 2 && e.Args[0] == "--token-reminder-smoke";
        var dockIconTest = e.Args.Length == 2 && e.Args[0] == "--dock-icon-smoke";
        var connectionTest = e.Args.Length == 2 && e.Args[0] == "--connection-smoke";
        var inputTest = e.Args.Length == 2 && e.Args[0] == "--input-smoke";
        var messageTest = inputTest || modeTest || tokenReminderTest || startupTest || typingTest || variantTest || dockIconTest || connectionTest || e.Args.Length == 2 && e.Args[0] is "--message-smoke" or "--message-close-smoke";
        var probeSuffix = messageTest ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(e.Args[1]))))[..12] : "";
        _instance = new Mutex(true, dockHitTest ? "Local\\ClearDeskDockHitProbe" : messageTest ? "Local\\ClearDeskMessageProbe-" + probeSuffix : "Local\\ClearDeskDesktopAgent", out var first);
        if (!first) { MessageBox.Show("Aurora已经在运行，请从任务栏或系统托盘打开。", "Aurora"); Shutdown(); return; }
        try
        {
            var work = SystemParameters.WorkArea;
            var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
            var dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClearDesk");
            if (messageTest || e.Args.Length == 2 && e.Args[0] is "--smoke-test" or "--capture-preview" or "--close-smoke" or "--desktop-smoke" or "--host-smoke" or "--music-visibility-smoke" or "--icons-probe" or "--icons-service-smoke" or "--icons-smoke" or "--icons-ai-smoke" or "--look-smoke" or "--look-ai-smoke" or "--rain-ai-smoke" or "--input-smoke" or "--dock-interaction-smoke" or "--dock-hit-smoke") dataRoot = Path.Combine(Path.GetFullPath(e.Args[1]), "data");
            _recovery = new(Path.Combine(dataRoot, "recovery"), new WindowsRecoveryCodec(), async (password, cancellation) =>
            {
                var settings = GatewaySettings.Load(dataRoot) ?? throw new InvalidOperationException("请先登录客户端账号。");
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation); deadline.CancelAfter(TimeSpan.FromSeconds(20));
                using var http = new System.Net.Http.HttpClient(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                await ClearDesk.GatewayProtocol.RecoveryPasswordProtocol.VerifyAsync(http, settings.Endpoint, settings.Token, password, deadline.Token);
                if (GatewaySettings.Load(dataRoot) != settings) throw new InvalidOperationException("客户端账号已变化，请重新验证。");
            });
            _recovery.Register("icons", new RecoveryIcons());
            _recovery.Register("taskbar", new TaskbarSettings());
            var settingsRecovery = new DesktopSettingsRecovery(dataRoot, _recovery); _recovery.Register("settings", settingsRecovery);
            var nativeWallpaper = new WindowsWallpaper();
            var wallpaper = new RecoveryWallpaper(nativeWallpaper, _recovery); _recovery.Register("wallpaper", wallpaper);
            var store = new StateStore(dataRoot, screen);
            var state = store.Load(out var warning);
            _music = new MusicSource();
            // Message animation acceptance needs a stationary Shell baseline;
            // real taskbar movement is covered by the dedicated taskbar probe.
            var desktop = messageTest ? new DesktopLayer(() => []) : new DesktopLayer();
            var visibilityTest = e.Args.Length == 2 && e.Args[0] == "--music-visibility-smoke" ? new TestMusicViewSource() : null;
            _host = new WidgetHost(visibilityTest is null ? _music : visibilityTest, desktop, dataRoot);
            var interactionTest = dockHitTest || e.Args.Length == 2 && e.Args[0] == "--dock-interaction-smoke";
            var entries = new DockEntries(dataRoot, interactionTest ? [Path.Combine(Path.GetFullPath(e.Args[1]), "fixtures")] : null, _recovery, settingsRecovery);
            IDockLauncher launcher = interactionTest ? new DockInteractionProbe.Launcher() : new DockLauncher(entries);
            if (!interactionTest) launcher = new RecoveryDockLauncher(launcher, _recovery);
            var icons = new DesktopIconService(dataRoot, () => Current.Windows.Cast<Window>().Select(desktop.VisibleBounds).OfType<IconRect>().ToArray());
            var dockScreen = dockHitTest ? screen with { Height = Math.Max(240, screen.Height / 2) } : screen;
            var dock = new DockHost(desktop, dockScreen, ownDock => Current.Windows.Cast<Window>().Where(window => window != ownDock && window != ownDock?.InputWindow).Select(window =>
            {
                var bounds = desktop.LayoutBounds(window);
                var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
                return bounds is { } rect ? new ScreenArea(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale) : null;
            }).OfType<ScreenArea>().ToArray(), new DockIcons(entries));
            _looks = new DesktopLookService(new RecoveryLookStore(new LookStore(dataRoot), dataRoot, settingsRecovery), dock, icons, entries.Contains, entries.Describe);
            var external = new RecoveryExternalActions(new WindowsActions(_music, icons, _looks, launcher), dataRoot, _recovery);
            ScreenArea[] Reserved() => Current.Windows.Cast<Window>().Where(window => window is not WidgetWindow).Select(window =>
            {
                var bounds = desktop.VisibleBounds(window); var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
                return bounds is { } rect ? new ScreenArea(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale) : null;
            }).OfType<ScreenArea>().ToArray();
            var controller = new DesktopController(state, screen, new RecoveryStateStore(store, dataRoot, settingsRecovery), _host, external, Reserved, () => WindowsWallpaper.CurrentLayout(screen));
            nativeWallpaper.BindLayout(() => controller.Snapshot, () => screen, Reserved);
            var variants = new AgentVariantPreferences(dataRoot, _recovery);
            var workFiles = new Aurora.Work.WorkWorkspace(AgentModePaths.DataRoot(dataRoot, AgentVariant.Pro));
            var personalization = new PersonalizationPreferences(dataRoot);
            var thinking = new ThinkingPreferences(dataRoot);
            try { workFiles.LoadLatest(); } catch (Exception error) when (error is IOException or InvalidDataException or System.Text.Json.JsonException) { warning += "\n工作记录无法读取；原文件保留。"; }
            _toolApprovalPolicy = new(async (operation, cancellation) =>
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (MainWindow is not MainWindow main) throw new OperationCanceledException("对话窗口不可用。");
                    main.ShowConversationToolRisk(operation.Context, operation.Tool + " · " + operation.Risk);
                });
                await Dispatcher.InvokeAsync(() => cancellation.ThrowIfCancellationRequested(), System.Windows.Threading.DispatcherPriority.Render);
            });
            IPlanner CreateModePlanner(GatewaySettings? gateway, AgentVariant mode)
            {
                if (gateway is null) return new UnavailableGatewayPlanner("请先登陆");
                _gatewayHttp ??= new(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                var modeRoot = AgentModePaths.DataRoot(dataRoot, mode);
                var light = mode == AgentVariant.Light;
                if (light) _browserTools ??= new(modeRoot, Path.Combine(modeRoot, "agent-workspace"), Dispatcher);
                if (!_modeTools.TryGetValue(mode, out var tools))
                {
                    tools = new(modeRoot, ApproveToolAsync, light ? new IsolatedDesktopTools(Path.Combine(modeRoot, "agent-workspace")) : null,
                        ToolProtectedRoots().Append(dataRoot), wallpaper: light ? wallpaper : null, recovery: _recovery, browser: light ? _browserTools : null,
                        organization: light ? new DesktopOrganizationTools(entries, _looks, Dispatcher, _recovery) : null,
                        work: light ? null : workFiles, approvalPolicy: _toolApprovalPolicy, executionGate: _conversationTools);
                    _modeTools.Add(mode, tools);
                }
                return new GatewayPlanner(new(_gatewayHttp, gateway.Endpoint, gateway.Token), modeRoot,
                    () => mode, icons.DescribeConfiguration, _looks.DescribeConfiguration, entries.Ids, tools: tools,
                    displayName: () => personalization.NameFor(gateway.Username), approvalEnabled: () => _toolApprovalPolicy?.Enabled == true,
                    permissionMode: () => _toolApprovalPolicy?.Mode ?? ClearDesk.GatewayProtocol.ToolPermissionMode.Manual,
                    reasoningEffort: () => thinking.Effort);
            }
            IPlanner CreatePlanner(GatewaySettings? gateway) => CreateModePlanner(gateway, variants.Current);
            IPlanner planner;
            GatewaySettings? startupSettings = null;
            if (messageTest || e.Args.Length == 2 && e.Args[0] == "--input-smoke") planner = new InputProbe.Planner();
            else
            {
                try { startupSettings = GatewaySettings.Load(dataRoot); planner = CreatePlanner(startupSettings); }
                catch (InvalidOperationException error) { planner = new UnavailableGatewayPlanner(error.Message); }
            }
            var inputScreen = messageTest ? screen with { Height = Math.Max(240, screen.Height / 2) } : screen;
            var window = new MainWindow(controller, _host, planner, inputScreen, warning, variants, new ChatHistoryStore(AgentModePaths.DataRoot(dataRoot, variants.Current)));
            if (!messageTest && !(e.Args.Length == 2 && e.Args[0] == "--input-smoke"))
                window.BindAgentModes(dataRoot, mode => CreateModePlanner(GatewaySettings.Load(dataRoot), mode));
            if (modeTest) window.BindAgentModes(dataRoot, _ => new InputProbe.Planner());
            window.BindProWindowSize(new(dataRoot, "pro-chat"));
            window.BindWindowPin(new(dataRoot));
            window.BindThinkingPreferences(thinking);
            window.BindPersonalization(personalization, startupSettings?.Username);
            window.BindWorkFiles(workFiles);
            dock.Bind(new DockInteractions(_looks, entries, launcher, () => window.IsBusy, window.ShowExternalError));
            MainWindow = window;
            window.BindToolApproval(_toolApprovalPolicy);
            window.BindApplicationActions(ApplicationLifecycle.Restart, () => new UpdateWindow(async (update, cancellation) =>
            {
                await ApplicationLifecycle.InstallAsync(update, cancellation);
                cancellation.ThrowIfCancellationRequested();
                _ = Dispatcher.BeginInvoke(new Action(window.Close));
            }));
            if (e.Args.Length == 0 || e.Args[0] is "--recovery-restart" or "--app-restart")
            {
                _updateHttp = new(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                var updates = new ClientUpdates(_updateHttp);
                window.BindUpdateAvailability(updates.CheckAsync);
            }
            window.BindRecovery(_recovery, dataRoot, () =>
            {
                var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Aurora.exe")) { UseShellExecute = false, CreateNoWindow = true };
                start.ArgumentList.Add("--recovery-restart"); start.ArgumentList.Add(Environment.ProcessId.ToString());
                try { using var restarted = System.Diagnostics.Process.Start(start); }
                finally { Shutdown(); }
            });
            if (!connectionTest) window.BindGatewayConnection(dataRoot, CreatePlanner,
                connectionPublished: settings => { if (settings is not null && _gatewayHttp is not null) _versionReporter.Observe(_gatewayHttp, settings); });
            if (!messageTest && startupSettings is not null && _gatewayHttp is not null) _versionReporter.Observe(_gatewayHttp, startupSettings);
            if (!messageTest) window.BindTokenReminder(async cancellation =>
            {
                var connection = GatewaySettings.Load(dataRoot);
                if (connection is null) return null;
                _gatewayHttp ??= new(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                var quota = await new ClearDesk.GatewayProtocol.GatewayClient(_gatewayHttp, connection.Endpoint, connection.Token).InspectTokenReminderAsync(cancellation);
                if (GatewaySettings.Load(dataRoot) == connection) _versionReporter.Observe(_gatewayHttp, connection);
                return quota;
            });
            if (window.SelectedVariant == AgentVariant.Light && (e.Args.Length == 0 || e.Args[0] is "--recovery-restart" or "--app-restart"))
                window.PrepareStartup(new StartupGreetingPreferences(dataRoot), personalization.NameFor(startupSettings?.Username));
            window.Show();
            if (e.Args.Length == 0 || e.Args[0] is "--recovery-restart" or "--app-restart")
                _tray = new TrayIconHost(window, Shutdown);
            desktop.AttachStandalone(window, window.Left, window.Top, window.PresentedHeight, avoidTaskbar: true);
            window.BindSurfaceResize((width, height, x, y) => desktop.ResizeSurface(window, width, height, x, y));
            window.BindVariantHost(standalone => desktop.SetStandalone(window, standalone));
            desktop.BindPopup(window, window.TokenReminderPopup);
            window.BindInputReveal(height => desktop.Reveal(window, height, window.PresentedWidth));
            if (e.Args.Length == 0 || e.Args[0] is "--recovery-restart" or "--app-restart")
            {
                var proRoot = AgentModePaths.DataRoot(dataRoot, AgentVariant.Pro);
                var memory = new UserMemoryStore(proRoot); var soul = new SoulStore(proRoot);
                ConversationServices CreateConversation(ConversationSession session, GatewaySettings? connection)
                {
                    var projectDirectory = Aurora.Tools.NativeToolRuntime.ValidateProjectWorkspace(session.Project.Directory, ToolProtectedRoots().Append(dataRoot));
                    var files = new Aurora.Work.WorkWorkspace(session.DataRoot, projectDirectory); files.LoadLatest();
                    if (connection is null) return new(new UnavailableGatewayPlanner("请点击头像登录账号或使用 API key。"), files);
                    _gatewayHttp ??= new(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                        { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                    var tools = new Aurora.Tools.NativeToolRuntime(session.DataRoot, ApproveToolAsync,
                        protectedRoots: ToolProtectedRoots().Append(dataRoot), recovery: _recovery, work: files,
                        approvalPolicy: _toolApprovalPolicy, workspaceRoot: projectDirectory,
                        approvalContext: session.Definition.Id, executionGate: _conversationTools);
                    try
                    {
                        var conversationPlanner = new GatewayPlanner(new(_gatewayHttp, connection.Endpoint, connection.Token), session.DataRoot,
                            () => AgentVariant.Pro, tools: tools, displayName: () => personalization.NameFor(connection.Username),
                            approvalEnabled: () => _toolApprovalPolicy?.Enabled == true,
                            permissionMode: () => _toolApprovalPolicy?.Mode ?? ClearDesk.GatewayProtocol.ToolPermissionMode.Manual,
                            reasoningEffort: () => session.Thinking.Effort);
                        conversationPlanner.BindProjectContext(session.DescribeContext, memory, soul);
                        return new(conversationPlanner, files, tools.ExportFromWindowAsync, tools.Dispose);
                    }
                    catch { tools.Dispose(); throw; }
                }
                _projectConversations = new(proRoot, ClearDesk.Desktop.MainWindow.DefaultProjectFolder, controller, screen, startupSettings, CreateConversation, window.DesktopOperations);
                window.BindProjectConversations(_projectConversations);
                BindControlApi(window, dataRoot, entries, wallpaper);
            }
            window.StartStartup(width => desktop.Reveal(window, window.PresentedHeight, width));
            _looks.Start();
            if (e.Args.Length == 0 || e.Args[0] is "--recovery-restart" or "--app-restart")
                window.BindModeIntroduction(new ModeIntroductionPreferences(dataRoot));
            if (dockIconTest) _ = DockIconProbe.RunAsync(Path.GetFullPath(e.Args[1]), dock, _looks);
            if (connectionTest) _ = GatewayConnectionProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, dataRoot);
            if (visibilityTest is null) _music.Start();
            else _ = MusicVisibilityProbe.RunAsync(Path.GetFullPath(e.Args[1]), _host, visibilityTest, screen);
            if (e.Args.Length == 2 && e.Args[0] == "--smoke-test")
                _ = window.RunSmokeAsync(Path.GetFullPath(e.Args[1]));
            if (e.Args.Length == 2 && e.Args[0] == "--capture-preview")
                _ = window.RunCapturePreviewAsync(Path.GetFullPath(e.Args[1]));
            if (e.Args.Length == 2 && e.Args[0] == "--close-smoke")
                _ = window.RunCloseSmokeAsync(Path.GetFullPath(e.Args[1]));
            if (e.Args.Length == 2 && e.Args[0] == "--desktop-smoke")
                _ = window.RunDesktopSmokeAsync(Path.GetFullPath(e.Args[1]));
            if (e.Args.Length == 2 && e.Args[0] == "--host-smoke")
                _ = window.RunHostSmokeAsync(Path.GetFullPath(e.Args[1]));
            if (e.Args.Length == 2 && e.Args[0] is "--icons-probe" or "--icons-service-smoke" or "--icons-smoke" or "--icons-ai-smoke")
                _ = DesktopIconProbe.RunAsync(Path.GetFullPath(e.Args[1]), e.Args[0], icons, window);
            if (e.Args.Length == 2 && e.Args[0] is "--look-smoke" or "--look-ai-smoke" or "--rain-ai-smoke")
                _ = DesktopLookProbe.RunAsync(Path.GetFullPath(e.Args[1]), e.Args[0], _looks, dock, icons, window, controller);
            if (e.Args.Length == 2 && e.Args[0] == "--input-smoke")
                _ = InputProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, controller);
            if (modeTest)
                _ = AgentModeProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, dataRoot);
            else if (tokenReminderTest)
                _ = TokenReminderProbe.RunAsync(Path.GetFullPath(e.Args[1]), window);
            else if (startupTest)
                _ = StartupMotionProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, desktop, controller, _host, inputScreen);
            else if (typingTest)
                _ = TypingMotionProbe.RunAsync(Path.GetFullPath(e.Args[1]), window);
            else if (variantTest)
                _ = AgentVariantProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, e.Args[0] == "--light-mark-smoke");
            else if (messageTest && !connectionTest && !inputTest)
                _ = e.Args[0] == "--message-close-smoke" ? MessageExpandProbe.RunCloseAsync(Path.GetFullPath(e.Args[1]), window) : MessageExpandProbe.RunAsync(Path.GetFullPath(e.Args[1]), window, controller, desktop);
            if (e.Args.Length == 2 && e.Args[0] == "--dock-interaction-smoke")
                _ = DockInteractionProbe.RunAsync(Path.GetFullPath(e.Args[1]), dock, _looks, entries, launcher, window, controller);
            if (dockHitTest)
                _ = DockHitProbe.RunAsync(Path.GetFullPath(e.Args[1]), dock, _looks, (DockInteractionProbe.Launcher)launcher);
        }
        catch (Exception error)
        {
            if (e.Args.Length == 2 && e.Args[0].StartsWith("--", StringComparison.Ordinal))
            { var output = Path.GetFullPath(e.Args[1]); Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
            else MessageBox.Show("启动失败：" + error.Message, "Aurora");
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _controlApi?.Abort();
        _projectConversations?.Dispose();
        foreach (var tools in _modeTools.Values) tools.Dispose();
        _versionReporter.Dispose(); _tray?.Dispose(); _toolApproval?.Close(); _browserTools?.Dispose(); _gatewayHttp?.Dispose(); _updateHttp?.Dispose(); _looks?.Dispose(); _host?.Dispose(); _music?.Dispose(); _recovery?.Dispose(); _instance?.Dispose(); base.OnExit(e);
    }
}
