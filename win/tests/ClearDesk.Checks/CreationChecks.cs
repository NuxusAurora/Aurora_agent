using System.Text.Json;
using ClearDesk.Core;

internal static class CreationChecks
{
    internal static async Task Run(Action<bool, string> check)
    {
        var screen = new ScreenArea(-1920, 20, 1920, 1040); var empty = new DesktopState(1, 0, []);
        var doc = new WidgetDocument("待办", "<button onclick='this.textContent=1'>完成</button>", 320, 200);
        void Reject(Action action, string name) { try { action(); throw new Exception(name); } catch (ArgumentException) { check(true, name); } }
        var created = Actions.Apply(empty, new("create_widget", Document: doc), screen);
        check(created.Widgets.Single() is { Id: "custom-1", Kind: "custom", Document: not null } && empty.Widgets.Length == 0, "custom document creates immutable independent state");
        var second = Actions.Apply(created, new("create_widget", Document: doc with { Title = "计算器", Width = 400 }), screen);
        check(second.Widgets.All(w => w.Y == screen.Y + 20) &&
            second.Widgets.Any(w => w.X == screen.X + 20) &&
            second.Widgets.Any(w => w.X + Actions.Size(w).Width == screen.X + screen.Width - 20),
            "default creation uses both upper corners before the middle");
        var cornerPair = second with { Widgets = second.Widgets.Select(w => w with { Document = doc }).ToArray() };
        var edgeStack = WidgetLayout.Arrange(cornerPair with { Widgets = [.. cornerPair.Widgets, new("custom-3", "custom", 0, 0, Document: doc)] }, screen, null);
        check(edgeStack.Widgets.All(w => w.X == screen.X + 20 || w.X + doc.Width == screen.X + screen.Width - 20) &&
            edgeStack.Widgets.Count(w => w.Y == screen.Y + 20) == 2,
            "third card extends down an edge while leaving the upper middle clear");
        var blockedCorner = new ScreenArea(screen.X, screen.Y, 400, 250);
        var fallback = WidgetLayout.Arrange(cornerPair, screen, null, [blockedCorner]);
        check(fallback.Widgets.Any(w => w.X + doc.Width == screen.X + screen.Width - 20 && w.Y == screen.Y + 20) &&
            fallback.Widgets.All(w => w.X >= blockedCorner.X + blockedCorner.Width + 16 || w.Y >= blockedCorner.Y + blockedCorner.Height + 16),
            "blocked upper corner falls back without touching reserved content");
        var centerQuiet = new WidgetLayoutMap(screen, 3, 1, [100, 0, 100]);
        var cornerWallpaper = WidgetLayout.Arrange(cornerPair, screen, "wallpaper", [], centerQuiet);
        check(cornerWallpaper.Widgets.All(w => w.Y == screen.Y + 20 && (w.X == screen.X + 20 || w.X + doc.Width == screen.X + screen.Width - 20)),
            "quiet wallpaper center does not displace available upper corners");
        check(second.Widgets.Select(w => w.Id).SequenceEqual(["custom-1", "custom-2"]), "custom identities allocate smallest available index");
        Reject(() => Actions.Apply(second, new("create_widget", Target: "custom-1", Document: doc), screen), "custom identity collision rejects");
        var updated = Actions.Apply(second, new("update_widget", Target: "custom-1", Document: doc with { Html = "<p>新内容</p>", Height = 350 }), screen);
        check(updated.Widgets[0].Document!.Height == 350 && second.Widgets[0].Document!.Height == 200, "document updates preserve prior snapshot");
        Reject(() => Actions.Apply(second, new("update_widget", Target: "clock-1", Document: doc), screen), "update rejects unsupported identity");
        foreach (var bad in new[] { doc with { Width = double.NaN }, doc with { Width = 801 }, doc with { Height = 99 }, doc with { Html = new string('x', 24001) }, doc with { Title = "" } })
            Reject(() => Actions.Apply(empty, new("create_widget", Document: bad), screen), "document bounds reject malformed size/content");
        var six = empty;
        for (var n = 0; n < 6; n++) six = Actions.Apply(six, new("create_widget", Document: doc), screen);
        Reject(() => Actions.Apply(six, new("create_widget", Document: doc), screen), "custom count bounded at six");
        var reserved = new ScreenArea(-1500, 600, 900, 450);
        var arranged = WidgetLayout.Arrange(six, screen, "grid", [reserved]);
        foreach (var widget in arranged.Widgets)
        {
            var size = Actions.Size(widget);
            check(widget.X >= screen.X && widget.Y >= screen.Y && widget.X + size.Width <= screen.X + screen.Width && widget.Y + size.Height <= screen.Y + screen.Height, "layout respects negative screen origin and bounds");
            check(widget.X + size.Width <= reserved.X || widget.X >= reserved.X + reserved.Width || widget.Y + size.Height <= reserved.Y || widget.Y >= reserved.Y + reserved.Height, "layout avoids actual reserved surface");
            foreach (var other in arranged.Widgets.Where(other => string.CompareOrdinal(other.Id, widget.Id) > 0))
            { var otherSize = Actions.Size(other); check(widget.X + size.Width + 16 <= other.X || other.X + otherSize.Width + 16 <= widget.X || widget.Y + size.Height + 16 <= other.Y || other.Y + otherSize.Height + 16 <= widget.Y, "layout separates authored cards with spacing"); }
        }
        Reject(() => WidgetLayout.Arrange(created, screen, "right", [screen]), "overflow rejects instead of stacking widgets");
        var map = new WidgetLayoutMap(screen, 2, 1, [0, 10]);
        var quiet = WidgetLayout.Arrange(created, screen, "wallpaper", [], map);
        check(quiet.Widgets[0].X + doc.Width <= screen.X + screen.Width / 2, "wallpaper map chooses quiet region");
        var subject = new ScreenArea(screen.X, screen.Y, screen.Width / 2, screen.Height);
        var protectedLayout = Actions.Apply(created, new("arrange_widgets", Anchor: "wallpaper", AvoidAreas: [subject]), screen, [], map);
        check(protectedLayout.Widgets[0].X >= subject.X + subject.Width, "semantic subject mask overrides quieter pixel region");
        Reject(() => Actions.Apply(created, new("arrange_widgets", AvoidAreas: [subject with { X = screen.X - 1 }]), screen), "subject mask rejects offscreen coordinates");
        Reject(() => WidgetLayout.Arrange(created, screen, "wallpaper", [], map with { Costs = [double.NaN, 0] }), "map rejects nonfinite costs");
        var external = new FakeExternal(); var store = new FakeStore(); var host = new FakeHost();
        var controller = new DesktopController(empty, screen, store, host, external, () => [screen]);
        try { await controller.ExecuteAsync(new("", [new("open_website", Url: "https://github.com/"), new("create_widget", Document: doc)]), 0); } catch (ArgumentException) { }
        check(external.Calls == 0 && controller.Snapshot.Widgets.Length == 0 && !controller.CanUndo, "full-batch layout preflight prevents earlier external side effects");
        controller = new(empty, screen, store, host, external);
        var report = await controller.ExecuteAsync(new("", [new("create_widget", Document: doc)]), 0);
        check(report.Success && controller.CanUndo && store.Current!.Widgets.Single().Document == doc, "custom state commits through existing store and undo");
        controller.Undo(); check(controller.Snapshot.Widgets.Length == 0 && host.Current.Widgets.Length == 0, "undo removes authored document and window state");
        var template = DesktopLooks.Templates[0] with { Widgets = DesktopLooks.CaptureWidgets(second, screen) };
        template.Validate();
        var restored = Actions.ValidateAndProject(empty, new("", DesktopLooks.WidgetActions(template, empty, screen)), screen);
        check(restored.Widgets.Length == 2 && restored.Widgets.All(w => w.Document is not null), "personal template recreates authored widget documents");
        var wire = JsonSerializer.Serialize(DesktopState.Initial, JsonData.Options);
        check(!wire.Contains("document") && JsonSerializer.Deserialize<DesktopState>(wire, JsonData.Options)!.Version == 1, "legacy component wire format remains compatible");
        check(!PlanSchema.Create().Contains("create_widget") && PlanSchema.Create(desktopCreation: true).Contains("document"), "schema only advertises creation to capable clients");
    }
}
