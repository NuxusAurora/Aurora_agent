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
    private Aurora.Tools.NativeToolRuntime? _nativeTools;
    private ToolApprovalWindow? _toolApproval;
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
        var dialog = await Dispatcher.InvokeAsync(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            var window = new ToolApprovalWindow(approval, cancellation); _toolApproval = window; window.Show(); return window;
        });
        try { return await dialog.Result; }
        finally { await Dispatcher.InvokeAsync(() => { if (ReferenceEquals(_toolApproval, dialog)) _toolApproval = null; }); }
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--native-tools-worker", var toolWorkspace, var owner] && int.TryParse(owner, out var ownerId))
        { ShutdownMode = ShutdownMode.OnExplicitShutdown; IsolatedDesktopTools.Serve(Path.GetFullPath(toolWorkspace), ownerId); Shutdown(); return; }
        if (e.Args is ["--native-tools-fixture", var fixture]) { NativeToolsProbe.ShowFixture(Path.GetFullPath(fixture)); return; }
        if (e.Args is ["--taskbar-smoke", var taskbarOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = TaskbarAvoidanceProbe.RunAsync(Path.GetFullPath(taskbarOutput)); return; }
        if (e.Args is ["--native-tools-smoke", var toolOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = NativeToolsProbe.RunAsync(Path.GetFullPath(toolOutput)); return; }
        if (e.Args is ["--desktop-create-smoke", var createOutput]) { ShutdownMode = ShutdownMode.OnExplicitShutdown; _ = DesktopCreationProbe.RunAsync(Path.GetFullPath(createOutput)); return; }
        var dockHitTest = e.Args.Length == 2 && e.Args[0] == "--dock-hit-smoke";
        var variantTest = e.Args.Length == 2 && e.Args[0] == "--variant-smoke";
        var dockIconTest = e.Args.Length == 2 && e.Args[0] == "--dock-icon-smoke";
        var connectionTest = e.Args.Length == 2 && e.Args[0] == "--connection-smoke";
        var messageTest = variantTest || dockIconTest || connectionTest || e.Args.Length == 2 && e.Args[0] is "--message-smoke" or "--message-close-smoke";
        var probeSuffix = messageTest ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(e.Args[1]))))[..12] : "";
        _instance = new Mutex(true, dockHitTest ? "Local\\ClearDeskDockHitProbe" : messageTest ? "Local\\ClearDeskMessageProbe-" + probeSuffix : "Local\\ClearDeskDesktopAgent", out var first);
        if (!first) { MessageBox.Show("Aurora已经在运行。按 Win+D 可看到桌面对话入口。", "Aurora"); Shutdown(); return; }
        try
        {
            var work = SystemParameters.WorkArea;
            var screen = new ScreenArea(work.Left, work.Top, work.Width, work.Height);
            var dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClearDesk");
            if (messageTest || e.Args.Length == 2 && e.Args[0] is "--smoke-test" or "--capture-preview" or "--close-smoke" or "--desktop-smoke" or "--host-smoke" or "--music-visibility-smoke" or "--icons-probe" or "--icons-service-smoke" or "--icons-smoke" or "--icons-ai-smoke" or "--look-smoke" or "--look-ai-smoke" or "--rain-ai-smoke" or "--input-smoke" or "--dock-interaction-smoke" or "--dock-hit-smoke") dataRoot = Path.Combine(Path.GetFullPath(e.Args[1]), "data");
            var store = new StateStore(dataRoot, screen);
            var state = store.Load(out var warning);
            _music = new MusicSource();
            var desktop = new DesktopLayer();
            var visibilityTest = e.Args.Length == 2 && e.Args[0] == "--music-visibility-smoke" ? new TestMusicViewSource() : null;
            _host = new WidgetHost(visibilityTest is null ? _music : visibilityTest, desktop, dataRoot);
            var interactionTest = dockHitTest || e.Args.Length == 2 && e.Args[0] == "--dock-interaction-smoke";
            var entries = new DockEntries(dataRoot, interactionTest ? [Path.Combine(Path.GetFullPath(e.Args[1]), "fixtures")] : null);
            IDockLauncher launcher = interactionTest ? new DockInteractionProbe.Launcher() : new DockLauncher(entries);
            var icons = new DesktopIconService(dataRoot, () => Current.Windows.Cast<Window>().Select(desktop.VisibleBounds).OfType<IconRect>().ToArray());
            var dockScreen = dockHitTest ? screen with { Height = Math.Max(240, screen.Height / 2) } : screen;
            var dock = new DockHost(desktop, dockScreen, ownDock => Current.Windows.Cast<Window>().Where(window => window != ownDock && window != ownDock?.InputWindow).Select(window =>
            {
                var bounds = desktop.LayoutBounds(window);
                var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
                return bounds is { } rect ? new ScreenArea(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale) : null;
            }).OfType<ScreenArea>().ToArray(), new DockIcons(entries));
            _looks = new DesktopLookService(new LookStore(dataRoot), dock, icons, entries.Contains, entries.Describe);
            var external = new WindowsActions(_music, icons, _looks, launcher);
            ScreenArea[] Reserved() => Current.Windows.Cast<Window>().Where(window => window is not WidgetWindow).Select(window =>
            {
                var bounds = desktop.VisibleBounds(window); var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
                return bounds is { } rect ? new ScreenArea(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale) : null;
            }).OfType<ScreenArea>().ToArray();
            var nativeWallpaper = new WindowsWallpaper();
            var controller = new DesktopController(state, screen, store, _host, external, Reserved, () => WindowsWallpaper.CurrentLayout(screen));
            nativeWallpaper.BindLayout(() => controller.Snapshot, () => screen, Reserved);
            var variants = new AgentVariantPreferences(dataRoot);
            IPlanner CreatePlanner(GatewaySettings? gateway)
            {
                if (gateway is null) return new UnavailableGatewayPlanner("请通过聊天顶部或标志右键的「账号」使用用户名和密码登录Aurora。");
                _gatewayHttp ??= new(new System.Net.Http.SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
                    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
                _nativeTools ??= new(dataRoot, ApproveToolAsync, new IsolatedDesktopTools(Path.Combine(dataRoot, "agent-workspace")), ToolProtectedRoots(), wallpaper: nativeWallpaper);
                return new GatewayPlanner(new(_gatewayHttp, gateway.Endpoint, gateway.Token), dataRoot,
                    () => variants.Current, icons.DescribeConfiguration, _looks.DescribeConfiguration, entries.Ids, tools: _nativeTools);
            }
            IPlanner planner;
            if (messageTest || e.Args.Length == 2 && e.Args[0] == "--input-smoke") planner = new InputProbe.Planner();
            else
            {
                try { planner = CreatePlanner(GatewaySettings.Load(dataRoot)); }
                catch (InvalidOperationException error) { planner = new UnavailableGatewayPlanner(error.Message); }
            }
            var inputScreen = messageTest ? screen with { Height = Math.Max(240, screen.Height / 2) } : screen;
            var window = new MainWindow(controller, _host, planner, inputScreen, warning, variants, new ChatHistoryStore(dataRoot));
            dock.Bind(new DockInteractions(_looks, entries, launcher, () => window.IsBusy, window.ShowExternalError));
            MainWindow = window;
            if (!connectionTest) window.BindGatewayConnection(dataRoot, CreatePlanner);
            window.Show();
            desktop.Attach(window, window.Left, window.Top, 6, 16, viewportHeight: window.PresentedHeight, avoidTaskbar: true);
            window.BindInputReveal(height => desktop.Reveal(window, height));
            _looks.Start();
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
            if (variantTest)
                _ = AgentVariantProbe.RunAsync(Path.GetFullPath(e.Args[1]), window);
            else if (messageTest && !connectionTest)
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
        _toolApproval?.Close(); _nativeTools?.Dispose(); _gatewayHttp?.Dispose(); _looks?.Dispose(); _host?.Dispose(); _music?.Dispose(); _instance?.Dispose(); base.OnExit(e);
    }
}
