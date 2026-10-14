using System.Text.Json;

namespace ClearDesk.Core;

public sealed record DockSettings(bool Enabled, string Style, double IconSize, string[] Items)
{
    public static DockSettings Initial => new(true, "light", 44, ["codex", "bilibili", "word", "vscode", "cloudmusic"]);
    public DockSettings Copy() => this with { Items = [.. Items] };
    public static readonly string[] AllowedItems = ["codex", "bilibili", "word", "vscode", "cloudmusic"];
    public static bool IsItemId(string? item) => item is not null && (AllowedItems.Contains(item) ||
        item.Length == 24 && item.StartsWith("desktop-", StringComparison.Ordinal) && item[8..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f') ||
        item.Length == 23 && item.StartsWith("recent-", StringComparison.Ordinal) && item[7..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f'));
    public DockSettings Validate()
    {
        if (Style is not ("light" or "dark") || !double.IsFinite(IconSize) || IconSize is < 32 or > 64 ||
            Items is null || Items.Length > 12 || Enabled && Items.Length == 0 || Items.Any(item => !IsItemId(item)) || Items.Distinct().Count() != Items.Length)
            throw new ArgumentException("底栏支持浅色/深色、32–64 的图标大小，以及最多 12 个不重复的已登记入口。");
        return Copy();
    }
    public DockSettings Patch(DesktopAction action) => new DockSettings(action.Enabled ?? Enabled, action.Anchor ?? Style, action.FontSize ?? IconSize, action.Items ?? (action.Enabled == true && Items.Length == 0 ? Initial.Items : Items)).Validate();
}

public sealed record TemplateWidget(string Kind, double X, double Y, double FontSize, string Color, string Appearance,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] WidgetDocument? Document = null);
public sealed record DesktopTemplate(string Id, string Name, string Description, string[] Tags, DockSettings Dock, string IconSide, string IconDensity, string[] Sources, TemplateWidget[]? Widgets = null)
{
    public DesktopTemplate Copy() => this with { Tags = [.. Tags], Dock = Dock.Copy(), Sources = [.. Sources], Widgets = Widgets is null ? null : [.. Widgets] };
    public DesktopTemplate Validate()
    {
        DesktopLooks.ValidateName(Id); DesktopLooks.ValidateName(Name);
        if (string.IsNullOrWhiteSpace(Description) || Description.Length > 200 || Tags is null || Tags.Length > 10 || Tags.Any(tag => string.IsNullOrWhiteSpace(tag) || tag.Length > 32) ||
            Sources is null || Sources.Length > 5 || Sources.Any(source => !Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != "https") ||
            IconSide is not ("left" or "right") || IconDensity is not ("normal" or "compact" or "spacious"))
            throw new ArgumentException("桌面模板配置不可用。");
        if (Widgets is not null)
        {
            if (Widgets.Length > WidgetLayout.MaximumWidgets || Widgets.Any(widget => widget is null || !double.IsFinite(widget.X) || !double.IsFinite(widget.Y) || widget.X is < 0 or > 1 || widget.Y is < 0 or > 1)) throw new ArgumentException("模板组件位置无效。");
            var counts = new Dictionary<string, int>();
            var records = Widgets.Select(widget => { counts.TryGetValue(widget.Kind, out var n); counts[widget.Kind] = ++n; return new Widget(widget.Kind + "-" + n, widget.Kind, widget.X, widget.Y, widget.FontSize, widget.Color, Appearance: widget.Appearance, Document: widget.Document); }).ToArray();
            Actions.ValidateStored(new(1, 0, records), new(0, 0, 1920, 1040));
        }
        var dock = (Dock ?? throw new ArgumentException("模板缺少底栏配置。")).Validate();
        return (this with { Dock = dock }).Copy();
    }
}

public static class DesktopLooks
{
    private static readonly DesktopTemplate[] BuiltIns = Load();
    public static DesktopTemplate[] Templates => BuiltIns.Select(template => template.Copy()).ToArray();
    public static TemplateWidget[] CaptureWidgets(DesktopState state, ScreenArea screen) => state.Widgets.Select(widget =>
    {
        var (width, height) = Actions.Size(widget);
        return new TemplateWidget(widget.Kind, Math.Clamp((widget.X - screen.X) / Math.Max(1, screen.Width - width), 0, 1), Math.Clamp((widget.Y - screen.Y) / Math.Max(1, screen.Height - height), 0, 1), widget.FontSize, widget.Color, widget.Appearance, widget.Document);
    }).ToArray();
    public static DesktopAction[] WidgetActions(DesktopTemplate template, DesktopState state, ScreenArea screen)
    {
        if (template.Widgets is null) return [];
        var actions = new List<DesktopAction>(); var projected = state.Copy();
        void Add(DesktopAction action) { projected = Actions.Apply(projected, action, screen); actions.Add(action); }
        foreach (var custom in state.Widgets.Where(widget => widget.Kind == "custom")) Add(new("remove_widget", Target: custom.Id));
        foreach (var kind in new[] { "clock", "lyrics", "cat" }) Add(new("set_" + kind + "_count", Count: template.Widgets.Count(widget => widget.Kind == kind)));
        foreach (var custom in template.Widgets.Where(widget => widget.Kind == "custom")) Add(new("create_widget", Document: custom.Document));
        foreach (var group in template.Widgets.GroupBy(widget => widget.Kind))
        {
            var live = projected.Widgets.Where(widget => widget.Kind == group.Key).ToArray(); var index = 0;
            foreach (var preset in group)
            {
                var target = live[index++]; var (width, height) = Actions.Size(target);
                Add(new("move_widget", Target: target.Id, Anchor: "absolute", X: screen.X + preset.X * Math.Max(0, screen.Width - width), Y: screen.Y + preset.Y * Math.Max(0, screen.Height - height)));
                if (target.Kind != "cat") Add(new("set_font", Target: target.Id, FontSize: preset.FontSize));
                Add(new("set_color", Target: target.Id, Color: preset.Color));
                Add(new("set_appearance", Target: target.Id, Anchor: preset.Appearance));
            }
        }
        return [.. actions];
    }
    public static void ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Length > 32 || name.Any(char.IsControl) || name.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new ArgumentException("模板名称需要是 1–32 个字，不能包含路径或控制字符。");
    }
    public static void ValidateAction(DesktopAction action)
    {
        if (action.Kind == "configure_dock")
        {
            DockSettings.Initial.Patch(action);
            if (action.Enabled is null && action.Anchor is null && action.FontSize is null && action.Items is null) throw new ArgumentException("请说明要调整底栏的哪一项。");
        }
        else if (action.Kind == "open_dock_item") { if (!DockSettings.IsItemId(action.Target)) throw new ArgumentException("只能打开已登记的底栏入口。"); }
        else ValidateName(action.Target);
    }
    private static DesktopTemplate[] Load()
    {
        using var source = typeof(DesktopLooks).Assembly.GetManifestResourceStream("ClearDesk.Core.Templates.builtin.json") ?? throw new InvalidOperationException("内置桌面模板缺失。");
        var templates = JsonSerializer.Deserialize<DesktopTemplate[]>(source, JsonData.Options) ?? throw new InvalidOperationException("内置桌面模板为空。");
        var validated = templates.Select(template => template.Validate()).ToArray();
        if (validated.Length == 0 || validated.Select(template => template.Id).Distinct().Count() != validated.Length || validated.Select(template => template.Name).Distinct().Count() != validated.Length)
            throw new InvalidOperationException("内置桌面模板身份无效。");
        return validated;
    }
}

public sealed record DockFrame(double X, double Y, double Width, double Height, double IconSize);
public static class DockLayout
{
    public static DockFrame Place(DockSettings settings, ScreenArea area, IReadOnlyList<ScreenArea> occupied)
    {
        settings.Validate();
        if (settings.Items.Length == 0) throw new ArgumentException("底栏已收起，没有要显示的图标。");
        if (!double.IsFinite(area.X) || !double.IsFinite(area.Y) || !double.IsFinite(area.Width) || !double.IsFinite(area.Height) || area.Width < 360 || area.Height < 240)
            throw new ArgumentException("底栏可用屏幕范围不足。");
        var size = Math.Min(settings.IconSize, (area.Width - 56) / settings.Items.Length - 20);
        if (size < 24) throw new ArgumentException("底栏入口太多，请先移除几个图标。");
        var width = settings.Items.Length * (size + 20) + 24;
        var height = size + 16;
        var left = area.X + 16; var right = area.X + area.Width - width - 16;
        var center = (left + right) / 2;
        var xs = new List<double> { center, left, right };
        for (var distance = 8.0; distance <= area.Width; distance += 8) { if (center - distance >= left) xs.Add(center - distance); if (center + distance <= right) xs.Add(center + distance); }
        for (var y = area.Y + area.Height - height - 16; y >= area.Y + 16; y -= 12)
            foreach (var x in xs.OrderBy(x => Math.Abs(x - center)))
                if (occupied.All(rect => x + width + 12 <= rect.X || x >= rect.X + rect.Width + 12 || y + height + 12 <= rect.Y || y >= rect.Y + rect.Height + 12))
                    return new(x, y, width, height, size);
        throw new ArgumentException("桌面没有足够空间放置底栏，请先移动小组件。");
    }
}
