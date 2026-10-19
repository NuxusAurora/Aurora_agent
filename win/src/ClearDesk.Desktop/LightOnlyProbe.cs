using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Aurora.ControlApi;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class LightOnlyProbe
{
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>(); var exit = 0;
        void Check(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
        var data = Path.Combine(output, "data"); Directory.CreateDirectory(data);
        // Retired preferences and data must neither activate a mode nor be rewritten.
        var legacy = Path.Combine(data, "pro"); Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(data, "agent-variant.txt"), "pro");
        File.WriteAllText(Path.Combine(legacy, "projects.json"), "invalid legacy fixture: preserve exactly");
        var history = new ChatHistoryStore(LightPaths.DataRoot(data)); history.Save([new("Aurora", "Light 记录")]);
        new ConversationFile<string>(Path.Combine(LightPaths.DataRoot(data), "draft.json"), "fixture", long.MaxValue, _ => true).TrySave("Light 草稿");
        var screen = new ScreenArea(0, 0, 1280, 800);
        using var host = new WidgetHost(new TestMusicViewSource(), new DesktopLayer());
        var controller = new DesktopController(DesktopState.Initial, screen, new StateStore(data, screen), host, new NoExternal());
        var main = new MainWindow(controller, host, new InputProbe.Planner(), screen, "", history);
        try
        {
            main.BindDraft(data); main.BindLightAccount();
            main.BindToolApproval(new Aurora.Tools.ToolApprovalPolicy((_, _) => Task.CompletedTask));
            main.Show(); await Render();
            Check(main.Title == "Aurora-light" && main.Width == 360 && main.ResizeMode == ResizeMode.NoResize, "legacy Pro preference starts compact Light");
            Check(main.Request.Text == "Light 草稿" && main.ChatHistory.Single().Text == "Light 记录", "Light draft and history keep their original paths");
            Check(main.LightAccountCompact.IsVisible && !main.Request.AcceptsReturn, "compact Light retains account menu and single input");
            main.MarkToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Render();
            Check(main.HistoryExpanded && main.LightAccountTop.IsVisible && main.OneClickApproval.IsVisible, "expanded Light keeps transcript, account and permissions");
            Check(!Visuals(main).OfType<RadioButton>().Any(), "mode selector has been removed from the visual tree");
            Check(!main.MoreFunctionsMenu.Items.OfType<MenuItem>().Any(item => item.Header?.ToString()?.Contains("Pro") == true), "settings have no mode introduction or Pro entry");
            Capture("light-expanded");
            var operations = main.CreateApiOperations(data, (_, _) => Task.FromResult(false));
            Check(!operations.Keys.Any(name => name.StartsWith("projects.") || name.StartsWith("conversations.") || name is "preferences.mode.set" or "ui.help.open"), "API has no project, Pro conversation or mode switching operations");
            var sessions = 0;
            await using (var backend = new DesktopApiBackend(main.Dispatcher, operations, (_, _, _) => { sessions++; throw new InvalidOperationException("unexpected tool session"); }))
            {
                var capabilities = await backend.DescribeAsync(new("light"), default);
                Check(!capabilities.Any(item => NativeToolCatalog.IsWork(item.Name.Replace("tools.", ""))), "API no longer advertises Office work tools");
                Check(capabilities.Any(item => item.Name == "chat.send") && capabilities.Any(item => item.Name == "tools.run_shell"), "Light chat and native tools remain discoverable");
                foreach (var target in new[] { new ApiTarget("pro"), new ApiTarget("light", "legacy-chat") })
                {
                    try { await backend.ExecuteAsync(new("tools.session.open", target, DesktopApiBackend.EmptySchema), new((_, _) => { }, (_, _) => "unused"), default); throw new InvalidOperationException("retired target accepted"); }
                    catch (ApiException error) { Check(error.Code == "invalid_target" && sessions == 0, "retired target rejected before creating runtime: " + target.Mode); }
                }
            }
            using var handler = new Handler(); using var http = new HttpClient(handler);
            var planner = new GatewayPlanner(new(http, new("https://fixture.invalid/"), "synthetic"), LightPaths.DataRoot(data));
            var plan = await planner.PlanAsync("你好", DesktopState.Initial, screen, default);
            Check(plan.Reply == "Light 回复" && handler.Input is { Variant: "light", WorkToolsAvailable: false }, "planner sends only Light with no work capability");
            Check(!typeof(MainWindow).Assembly.GetTypes().Any(type => type.Name is "ProjectConversationHub" or "ConversationSession" or "ThinkingThrottle" or "ModeIntroductionWindow" or "AgentVariantPreferences"), "Pro implementation types are absent from the assembly");
            Check(!typeof(Aurora.Tools.NativeToolRuntime).Assembly.GetReferencedAssemblies().Any(item => item.Name == "Aurora.Work"), "native tools no longer depend on Office workspace assembly");
            Check(File.ReadAllText(Path.Combine(data, "agent-variant.txt")) == "pro" && File.ReadAllText(Path.Combine(legacy, "projects.json")) == "invalid legacy fixture: preserve exactly", "retired data stays untouched");
            main.Request.Text = "保存 Light 草稿"; main.Close(); await Task.Delay(40);
            Check(new ConversationFile<string>(Path.Combine(LightPaths.DataRoot(data), "draft.json"), "fixture", long.MaxValue, _ => true).Load("") == "保存 Light 草稿", "closing persists the Light draft");
        }
        catch (Exception error) { exit = 1; File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); }
        finally
        {
            main.Close();
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(new { passed = exit == 0, checks }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Shutdown(exit);
        }
        async Task Render() { await Task.Delay(650); await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle); }
        void Capture(string name)
        {
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(main.CapturePanel()));
            using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
        }
    }
    private static IEnumerable<DependencyObject> Visuals(DependencyObject view)
    {
        yield return view;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(view); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(view, i))) yield return child;
    }
    private sealed class NoExternal : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No external effects in Light probe.");
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal GatewayRequest? Input;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Input = JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation), JsonData.Options);
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new GatewayReply(new("Light 回复", []), 1, TaskComplete: true), JsonData.Options)) };
        }
    }
}
