using System.Text.Json;
using ClearDesk.Core;

var screen = new ScreenArea(0, 0, 1920, 1040);
var checks = 0;
void Assert(bool value, string name) { if (!value) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS " + name); }
void Reject(Action run, string name) { try { run(); } catch (ArgumentException) { Assert(true, name); return; } throw new Exception("FAIL accepted: " + name); }
var store = new FakeStore(); var host = new FakeHost(); var external = new FakeExternal();
var controller = new DesktopController(DesktopState.Initial, screen, store, host, external);
var report = await controller.ExecuteAsync(new("", [new("set_lyrics_count", Count: 2), new("set_cat_count", Count: 1)]), 0);
Assert(report.Success && host.Current.Widgets.Length == 3, "create two distinct lyrics windows and a cat");
var original = controller.Snapshot;
Assert(original.Widgets.Select(x => x.Id).Distinct().Count() == 3, "stable unique instance identities");
await controller.ExecuteAsync(new("", [new("set_font", Target: "lyrics-2", FontSize: 28), new("move_widget", Target: "cat-1", Anchor: "below", Reference: "lyrics-1")]), original.Revision);
Assert(controller.Snapshot.Widgets.Single(x => x.Id == "lyrics-1").FontSize == 20 && controller.Snapshot.Widgets.Single(x => x.Id == "lyrics-2").FontSize == 28, "instance styles stay independent");
Assert(controller.Snapshot.Widgets.Single(x => x.Id == "cat-1").Y == 290, "relative placement uses referenced bounds");
var undone = await controller.ExecuteAsync(new("", [new("undo")]), controller.Snapshot.Revision);
Assert(undone.Success && controller.Snapshot.Widgets.SequenceEqual(original.Widgets), "AI undo action restores full compound adjustment");
Reject(() => Actions.ValidateAndProject(controller.Snapshot, new("", [new("undo"), new("open_website", Url: "https://www.bilibili.com/")]), screen), "undo cannot mix with external actions");
Reject(() => Actions.ValidateAndProject(controller.Snapshot, new("", [new("quit"), new("set_cat_count", Count: 0)]), screen), "quit cannot discard pending operations");
var empty = new DesktopController(DesktopState.Initial, screen, new FakeStore(), new FakeHost(), new FakeExternal());
Assert(!(await empty.ExecuteAsync(new("", [new("undo")]), 0)).Success, "no history undo reports no change truthfully");
var importPlan = new ActionPlan("", [new("open_website", Url: "https://www.bilibili.com/"), new("import_lrc", LrcPath: @"C:\Music\song.lrc")]);
try { await controller.ExecuteAsync(importPlan, controller.Snapshot.Revision, userRequest: "导入歌词"); throw new Exception("invented path accepted"); } catch (ArgumentException) { Assert(external.Calls == 0, "invented file path rejects entire batch before launching website"); }
Reject(() => Actions.ValidateLrcPath(@"\\server\music\song.lrc"), "network LRC paths are rejected");
Reject(() => Actions.ValidateLrcPath(@"C:\Music\script.ps1"), "import accepts only LRC");
Reject(() => Actions.ValidateLrcPath("song.lrc"), "import requires full local path");
var imported = await controller.ExecuteAsync(new("", [new("import_lrc", LrcPath: @"C:\Music\song.lrc")]), controller.Snapshot.Revision, userRequest: @"导入 C:\Music\song.lrc");
Assert(imported.Success && external.Calls == 1 && controller.Snapshot.Widgets.SequenceEqual(original.Widgets), "explicit user path reaches import adapter without changing layout");
external.Calls = 0;
var copied = controller.Snapshot; copied.Widgets[0] = copied.Widgets[0] with { FontSize = 38 };
Assert(controller.Snapshot.Widgets[0].FontSize == 20, "snapshot array cannot mutate controller state");
Reject(() => Actions.ValidateAndProject(controller.Snapshot, new("", [new("open_website", Url: "https://www.bilibili.com/"), new("set_lyrics_count", Count: 500)]), screen), "whole plan rejects excessive windows");
try { await controller.ExecuteAsync(new("", [new("open_website", Url: "https://www.bilibili.com/"), new("move_widget", Target: "missing", Anchor: "center")]), controller.Snapshot.Revision); } catch (ArgumentException) { }
Assert(external.Calls == 0, "invalid later action prevents preceding external side effect");
foreach (var badUrl in new[] { "file:///C:/Windows/System32/cmd.exe", "javascript:alert(1)", "https://www.bilibili.com.evil.example/", "https://user:password@www.bilibili.com/", "https://127.0.0.1/", "https://www.bilibili.com:8443/" })
    Reject(() => Actions.ValidateUrl(badUrl), "reject unsafe URL " + badUrl.Split(':')[0]);
Assert(Actions.ValidateUrl("https://www.bilibili.com/").Host == "www.bilibili.com", "accept actual Bilibili HTTPS");
Reject(() => Actions.Apply(controller.Snapshot, new("move_widget", Target: "lyrics-1", Anchor: "absolute", X: double.NaN, Y: 0), screen), "reject non-finite coordinate");
await controller.ExecuteAsync(new("", [new("move_widget", Target: "lyrics-1", Anchor: "absolute", X: -9999, Y: 9999)]), controller.Snapshot.Revision);
Assert(controller.Snapshot.Widgets[0].X == 0 && controller.Snapshot.Widgets[0].Y == 846, "clamp against working area and widget size");
try { await controller.ExecuteAsync(new("", [new("set_cat_count", Count: 3)]), original.Revision); throw new Exception("stale accepted"); } catch (InvalidOperationException) { Assert(true, "reject stale AI plan after a newer adjustment"); }
var beforeFailure = controller.Snapshot;
store.Fail = true;
var failedSave = await controller.ExecuteAsync(new("", [new("set_lyrics_count", Count: 4)]), beforeFailure.Revision);
Assert(!failedSave.Success && controller.Snapshot.Widgets.SequenceEqual(beforeFailure.Widgets) && host.Current.Widgets.SequenceEqual(beforeFailure.Widgets), "storage failure keeps state and rendered widgets consistent");
store.Fail = false; host.FailNext = true;
var failedHost = await controller.ExecuteAsync(new("", [new("set_cat_count", Count: 2)]), beforeFailure.Revision);
Assert(!failedHost.Success && store.Current!.Widgets.SequenceEqual(beforeFailure.Widgets) && controller.Snapshot.Widgets.SequenceEqual(beforeFailure.Widgets), "host failure rolls storage and state back");
external.Fail = true;
var externalFail = await controller.ExecuteAsync(new("", [new("set_cat_count", Count: 2), new("open_website", Url: "https://www.bilibili.com/"), new("set_font", Target: "lyrics-1", FontSize: 30)]), controller.Snapshot.Revision);
Assert(externalFail.Results.Length == 2 && !externalFail.Success && controller.Snapshot.Widgets[0].FontSize == 20, "external failure reports actual partial completion and stops remaining actions");
controller.Undo(); Assert(controller.Snapshot.Widgets.SequenceEqual(beforeFailure.Widgets), "successful part remains undoable after external failure");
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    try { await controller.ExecuteAsync(new("", [new("set_cat_count", Count: 3)]), controller.Snapshot.Revision, cancel.Token); } catch (OperationCanceledException) { }
    Assert(controller.Snapshot.Widgets.SequenceEqual(beforeFailure.Widgets), "cancellation before execution leaves state unchanged");
}
var saved = JsonSerializer.Serialize(controller.Snapshot, JsonData.Options);
Assert(Actions.ValidateStored(JsonSerializer.Deserialize<DesktopState>(saved, JsonData.Options)!, screen).Widgets.SequenceEqual(controller.Snapshot.Widgets), "versioned state round trips");
Reject(() => Actions.ValidateStored(new(9, 0, []), screen), "unknown persistence version rejected");
Reject(() => Actions.ValidateStored(new(1, 0, [null!]), screen), "null stored widget rejected cleanly");
Reject(() => Actions.ValidateStored(new(1, 0, [new("cat-1", "lyrics", 0, 0)]), screen), "persisted identity must match kind");
Assert(!Actions.ValidateStored(new(1, 0, [new("lyrics-1", "lyrics", 36, 80, Pinned: true)]), screen).Widgets[0].Pinned, "legacy floating pin normalizes to desktop mode");
Reject(() => Actions.Apply(controller.Snapshot, new("set_pinned", Target: "all_widgets", Enabled: true), screen), "desktop mode cannot create topmost overlays");
using var schema = JsonDocument.Parse(PlanSchema.Create(desktopCreation: true));
Assert(schema.RootElement.GetProperty("additionalProperties").GetBoolean() == false && schema.RootElement.GetProperty("properties").GetProperty("actions").GetProperty("items").GetProperty("properties").GetProperty("kind").GetProperty("enum").GetArrayLength() == Actions.Kinds.Length, "schema derives supported actions from shared contract");
var lines = Lrc.Parse("[offset:500]\n[00:01.00][00:03.00]自写的第一行\n[00:05.50]自写的第二行");
Assert(lines.Length == 3 && Lrc.Current(lines, TimeSpan.FromSeconds(0.6)) == "自写的第一行" && Lrc.Current(lines, TimeSpan.FromSeconds(5.1)) == "自写的第二行", "LRC supports multiple timestamps and offsets");
Reject(() => Lrc.Parse("no timestamp"), "invalid lyrics rejected instead of fake playback");
var gridArea = new IconRect(-100, 20, 400, 300);
var gridCell = new IconPoint(100, 100);
var rightGrid = IconGrid.Arrange(4, gridArea, gridCell, "right", []);
Assert(rightGrid.SequenceEqual(new IconPoint[] { new(200, 20), new(200, 120), new(200, 220), new(100, 20) }), "right icon grid fills columns with consistent spacing");
Assert(IconGrid.Arrange(1, gridArea, gridCell, "left", []).Single() == new IconPoint(-100, 20), "left grid supports negative desktop coordinates");
Assert(IconGrid.Arrange(0, gridArea, gridCell, "right", []).Length == 0, "empty desktop needs no icon movement");
var obstacle = new IconRect(200, 120, 100, 180);
var avoided = IconGrid.Arrange(4, gridArea, gridCell, "right", [obstacle]);
Assert(avoided.All(point => !obstacle.Intersects(new(point.X, point.Y, 100, 100))) && avoided.Distinct().Count() == 4, "icon cells avoid desktop widgets without overlapping");
Assert(avoided.All(point => gridArea.Contains(point) && point.X + 100 <= gridArea.Right && point.Y + 100 <= gridArea.Bottom), "all icon cells remain inside working area");
Reject(() => IconGrid.Arrange(13, gridArea, gridCell, "right", []), "overflow rejects layout before moving icons");
Reject(() => IconGrid.Arrange(1, gridArea, new(0, 100), "right", []), "invalid icon spacing rejected");
Reject(() => Actions.Apply(controller.Snapshot, new("arrange_icons", Target: "middle"), screen), "invalid icon side rejected");
Reject(() => Actions.Apply(controller.Snapshot, new("arrange_icons", Target: "right", Anchor: "arbitrary"), screen), "invalid icon density rejected");
var iconsState = controller.Snapshot;
var iconAction = new DesktopAction("arrange_icons", Target: "right", Anchor: "compact");
Assert(Actions.IsExternal(iconAction) && Actions.IsExternal(new("restore_icons")) && Actions.Apply(iconsState, iconAction, screen) == iconsState, "icon operations belong to platform and preserve widget state");
external.Calls = 0; external.Fail = false;
try { await controller.ExecuteAsync(new("", [iconAction, new("arrange_icons", Target: "invalid")]), iconsState.Revision); } catch (ArgumentException) { }
Assert(external.Calls == 0, "invalid later icon action prevents whole plan side effects");
var templates = DesktopLooks.Templates;
Assert(templates.Length == 4 && templates.All(template => template.Sources.Length > 0), "four callable templates declare research sources");
templates[0].Dock.Items[0] = "invalid";
Assert(DesktopLooks.Templates[0].Dock.Items[0] == "codex", "template snapshots isolate nested arrays");
var settings = DockSettings.Initial;
const string desktopEntry = "desktop-0123456789abcdef";
Assert(DockSettings.IsItemId(desktopEntry) && !DockSettings.IsItemId("desktop-../../cmd.exe") && !DockSettings.IsItemId("desktop-0123456789ABCDEF") && !DockSettings.IsItemId(null), "desktop entry IDs accept opaque lowercase identity only");
Assert(settings.Patch(new("configure_dock", Items: [desktopEntry])).Items.SequenceEqual([desktopEntry]), "core dock accepts registered ID shape without knowing native paths");
Reject(() => settings.Patch(new("configure_dock", Items: Enumerable.Range(0, 13).Select(n => "desktop-" + n.ToString("x16")).ToArray())), "dock refuses more than twelve entries");
var emptyDock = settings.Patch(new("configure_dock", Enabled: false, Items: []));
Assert(!emptyDock.Enabled && emptyDock.Items.Length == 0 && emptyDock.Patch(new("configure_dock", Enabled: true)).Items.SequenceEqual(settings.Items), "last unpin hides dock and explicit enable restores default entries");
Reject(() => DockLayout.Place(emptyDock, screen, []), "empty dock has no renderable frame");
Reject(() => DockLayout.Place(settings.Patch(new("configure_dock", Items: Enumerable.Range(0, 12).Select(n => "desktop-" + n.ToString("x16")).ToArray())), new(0, 0, 360, 240), []), "narrow dock refuses unreadable icon sizes");
var beforeDockLaunch = DesktopState.Initial;
Assert(Actions.IsExternal(new("open_dock_item", Target: desktopEntry)) && Actions.Apply(beforeDockLaunch, new("open_dock_item", Target: desktopEntry), screen) == beforeDockLaunch, "dock launches stay external to widget state");
Reject(() => Actions.Apply(DesktopState.Initial, new("open_dock_item", Target: "C:\\arbitrary.exe"), screen), "model cannot launch a path through dock target");
using var dockSchema = JsonDocument.Parse(PlanSchema.Create(["vscode", desktopEntry]));
Assert(dockSchema.RootElement.GetProperty("properties").GetProperty("actions").GetProperty("items").GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("enum").EnumerateArray().Select(value => value.GetString()).SequenceEqual(["vscode", desktopEntry]), "schema takes actual registered catalog IDs");
var patched = settings.Patch(new("configure_dock", FontSize: 52));
Assert(patched.IconSize == 52 && patched.Style == settings.Style && patched.Items.SequenceEqual(settings.Items), "dock fine adjustment preserves omitted settings");
patched.Items[0] = "invalid";
Assert(settings.Items[0] == "codex", "dock patches isolate source item array");
foreach (var bad in new DesktopAction[] { new("configure_dock", Items: []), new("configure_dock", Items: ["word", "word"]), new("configure_dock", Items: ["powershell"]), new("configure_dock", Anchor: "glass-script"), new("configure_dock", FontSize: double.NaN), new("configure_dock", FontSize: 100), new("save_template", Target: "../theme"), new("configure_dock") })
    Reject(() => Actions.Apply(controller.Snapshot, bad, screen), "reject unsupported dock/template parameter " + bad.Kind);
var smallArea = new ScreenArea(-360, 12, 360, 240);
var frame = DockLayout.Place(settings, smallArea, []);
Assert(frame.X >= smallArea.X && frame.Y >= smallArea.Y && frame.X + frame.Width <= smallArea.X + smallArea.Width && frame.Y + frame.Height <= smallArea.Y + smallArea.Height, "dock fits a narrow screen and negative origin");
var blocked = new ScreenArea(frame.X, frame.Y, frame.Width, frame.Height);
var avoidedDock = DockLayout.Place(settings, screen, [new(0, 900, 1920, 140)]);
Assert(avoidedDock.Y + avoidedDock.Height + 12 <= 900, "dock avoids occupied desktop surfaces");
Reject(() => DockLayout.Place(settings, smallArea, [smallArea]), "dock refuses a fully occupied working area");
external.Calls = 0;
try { await controller.ExecuteAsync(new("", [new("open_website", Url: "https://www.bilibili.com/"), new("configure_dock", Items: ["cmd"])]), controller.Snapshot.Revision); } catch (ArgumentException) { }
Assert(external.Calls == 0, "invalid dock command rejects whole batch before launching website");
Assert(Actions.IsExternal(new("apply_template", Target: "mac-light")) && Actions.Apply(iconsState, new("configure_dock", Enabled: false), screen) == iconsState, "looks remain separate from widget state and history");
external.RejectTemplate = true;
try { await controller.ExecuteAsync(new("", [new("open_website", Url: "https://www.bilibili.com/"), new("apply_template", Target: "missing")]), controller.Snapshot.Revision); } catch (ArgumentException) { }
Assert(external.Calls == 0, "platform template catalog preflight runs before any external effect");
var clockState = Actions.Apply(DesktopState.Initial, new("set_clock_count", Count: 1), screen);
Assert(clockState.Widgets.Single(widget => widget.Kind == "clock").FontSize == 44, "create one independent clock with readable type");
Reject(() => Actions.Apply(clockState, new("set_clock_count", Count: 2), screen), "clock count remains bounded");
var enlargedClock = Actions.Apply(clockState, new("set_font", Target: "clock-1", FontSize: 56), screen);
Assert(enlargedClock.Widgets.Single(widget => widget.Kind == "clock").FontSize == 56, "clock supports larger type without changing lyrics");
Reject(() => Actions.Apply(clockState, new("set_appearance", Target: "clock-1", Anchor: "script"), screen), "widget appearance stays within supported modes");
var rain = DesktopLooks.Templates.Single(template => template.Id == "rain-calm");
var nonconsecutive = new DesktopState(1, 0, [new("lyrics-2", "lyrics", 36, 80), new("cat-2", "cat", 420, 80)]);
var recipe = DesktopLooks.WidgetActions(rain, nonconsecutive, screen);
var rainy = Actions.ValidateAndProject(nonconsecutive, new("", recipe), screen);
Assert(rainy.Widgets.Length == 2 && rainy.Widgets.Any(widget => widget.Id == "lyrics-2") && rainy.Widgets.Any(widget => widget.Kind == "clock"), "full template replaces families while preserving retained identities");
Assert(rainy.Widgets.All(widget => widget.X >= 0 && widget.Y >= 0 && widget.X + Actions.Size(widget).Width <= screen.Width && widget.Y + Actions.Size(widget).Height <= screen.Height), "template positions stay within working area");
var capturedRain = rain with { Widgets = DesktopLooks.CaptureWidgets(rainy, screen) };
var recreated = Actions.ValidateAndProject(DesktopState.Initial, new("", DesktopLooks.WidgetActions(capturedRain, DesktopState.Initial, screen)), screen);
Assert(recreated.Widgets.OrderBy(widget => widget.Kind).Zip(rainy.Widgets.OrderBy(widget => widget.Kind)).All(pair => pair.First.Kind == pair.Second.Kind && Math.Abs(pair.First.X - pair.Second.X) < 0.001 && Math.Abs(pair.First.Y - pair.Second.Y) < 0.001 && pair.First.Appearance == pair.Second.Appearance), "saved template recreates component geometry and appearance");
Reject(() => (rain with { Widgets = [new("clock", double.NaN, 0, 44, "#243443", "light")] }).Validate(), "template rejects malformed component positions");
Reject(() => (rain with { Dock = null! }).Validate(), "template rejects missing dock without a null dereference");
var detachedTemplate = rain.Copy(); detachedTemplate.Widgets![0] = detachedTemplate.Widgets[0] with { X = 0.9 };
Assert(rain.Widgets![0].X == 0.04, "template widget arrays are detached snapshots");
await CreationChecks.Run(Assert);
Console.WriteLine($"{checks} checks passed");

sealed class FakeStore : IStateStore
{
    public bool Fail; public DesktopState? Current;
    public void Save(DesktopState state) { if (Fail) throw new IOException("fake storage failure"); Current = state.Copy(); }
}
sealed class FakeHost : IWidgetHost
{
    public bool FailNext; public DesktopState Current = DesktopState.Initial;
    public void Apply(DesktopState state) { if (FailNext) { FailNext = false; throw new InvalidOperationException("fake host failure"); } Current = state.Copy(); }
}
sealed class FakeExternal : IExternalActions
{
    public int Calls; public bool Fail; public bool RejectTemplate;
    public void ValidatePlan(ActionPlan plan) { if (RejectTemplate && plan.Actions.Any(action => action.Kind == "apply_template")) throw new ArgumentException("unknown template fixture"); }
    public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
    { Calls++; if (Fail) throw new IOException("fake launch failure"); return Task.FromResult("launched"); }
}
