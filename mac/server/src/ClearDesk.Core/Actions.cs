using System.Text.RegularExpressions;

namespace ClearDesk.Core;

public static partial class Actions
{
    public static readonly string[] Kinds = ["set_lyrics_count", "set_cat_count", "set_clock_count", "set_appearance", "move_widget", "set_font", "set_color", "remove_widget", "open_website", "open_app", "media_control", "undo", "import_lrc", "quit", "arrange_icons", "restore_icons", "set_icons_visible", "configure_dock", "apply_template", "save_template", "open_dock_item", "create_widget", "update_widget", "arrange_widgets"];
    public static readonly string[] Apps = ["cloudmusic", "vscode", "word", "codex"];
    private static readonly HashSet<string> WebHosts = new(StringComparer.OrdinalIgnoreCase)
    { "www.bilibili.com", "bilibili.com", "music.163.com", "github.com", "chatgpt.com", "www.bing.com", "www.google.com" };

    public static bool IsExternal(DesktopAction action) => action.Kind is "open_website" or "open_app" or "media_control" or "import_lrc" or "quit" or "arrange_icons" or "restore_icons" or "set_icons_visible" or "configure_dock" or "apply_template" or "save_template" or "open_dock_item";
    public static readonly string[] CreationKinds = ["create_widget", "update_widget", "arrange_widgets"];
    public static (double Width, double Height) Size(Widget widget) => widget.Kind switch { "custom" when widget.Document is not null => (widget.Document.Width, widget.Document.Height), "lyrics" => (360, 194), "clock" => (288, 156), _ => (178, 188) };

    public static DesktopState ValidateAndProject(DesktopState state, ActionPlan plan, ScreenArea screen, IReadOnlyList<ScreenArea>? reserved = null, WidgetLayoutMap? map = null)
    {
        if (plan.Actions is null || plan.Actions.Length > 72) throw new ArgumentException("一次最多执行 72 个展开后的操作。");
        if (plan.Actions.Any(x => x?.Kind is "undo" or "quit") && plan.Actions.Length != 1)
            throw new ArgumentException("撤销或退出需要单独说一句。");
        var projected = state.Copy();
        foreach (var action in plan.Actions) projected = Apply(projected, action, screen, reserved, map);
        ValidateStored(projected, screen);
        return projected;
    }

    public static DesktopState ValidateStored(DesktopState state, ScreenArea screen)
    {
        if (state.Version != 1 || state.Widgets is null || state.Widgets.Length > WidgetLayout.MaximumWidgets || state.Revision < 0)
            throw new ArgumentException("桌面配置版本或内容不受支持。");
        if (state.Widgets.Any(x => x is null)) throw new ArgumentException("桌面配置含有空组件。");
        if (state.Widgets.Select(x => x.Id).Distinct().Count() != state.Widgets.Length)
            throw new ArgumentException("组件身份重复。");
        foreach (var widget in state.Widgets)
        {
            if (widget is null || widget.Kind is not ("lyrics" or "cat" or "clock" or "custom") || widget.Id is null || !IdPattern().IsMatch(widget.Id) || !widget.Id.StartsWith(widget.Kind + "-", StringComparison.Ordinal) || widget.Appearance is not ("light" or "dark") ||
                !double.IsFinite(widget.X) || !double.IsFinite(widget.Y) || !double.IsFinite(widget.FontSize) ||
                widget.FontSize < 12 || widget.FontSize > (widget.Kind == "clock" ? 56 : 38) || widget.Color is null || !ColorPattern().IsMatch(widget.Color))
                throw new ArgumentException("桌面配置包含无效组件。");
            if (widget.Kind == "custom") WidgetLayout.ValidateDocument(widget.Document);
            else if (widget.Document is not null) throw new ArgumentException("内置组件不能携带自定义代码。");
        }
        if (state.Widgets.Count(x => x.Kind == "lyrics") > 4 || state.Widgets.Count(x => x.Kind == "cat") > 3 || state.Widgets.Count(x => x.Kind == "clock") > 1 || state.Widgets.Count(x => x.Kind == "custom") > WidgetLayout.MaximumCustomWidgets)
            throw new ArgumentException("组件数量超出范围。");
        return state with { Widgets = state.Widgets.Select(x => Clamp(x with { Pinned = false }, screen)).ToArray() };
    }

    public static DesktopState Apply(DesktopState state, DesktopAction action, ScreenArea screen, IReadOnlyList<ScreenArea>? reserved = null, WidgetLayoutMap? map = null)
    {
        if (action is null || !Kinds.Contains(action.Kind)) throw new ArgumentException("这个桌面操作暂不支持。");
        if (!double.IsFinite(screen.Width) || !double.IsFinite(screen.Height) || screen.Width < 360 || screen.Height < 240)
            throw new ArgumentException("屏幕范围不可用。");
        var list = state.Widgets.ToList();
        if (action.AvoidAreas is { } avoid)
        {
            if (!CreationKinds.Contains(action.Kind) || avoid.Length > 8 || avoid.Any(area => area is null || !double.IsFinite(area.X) || !double.IsFinite(area.Y) || !double.IsFinite(area.Width) || !double.IsFinite(area.Height) ||
                area.Width <= 0 || area.Height <= 0 || area.X < screen.X || area.Y < screen.Y || area.X + area.Width > screen.X + screen.Width || area.Y + area.Height > screen.Y + screen.Height))
                throw new ArgumentException("壁纸主体避让区域需要最多8个屏幕内的有效矩形。");
            reserved = (reserved ?? []).Concat(avoid).ToArray();
        }
        switch (action.Kind)
        {
            case "arrange_widgets":
                if (action.Target is not (null or "all_widgets")) throw new ArgumentException("自动排列适用于all_widgets。");
                return WidgetLayout.Arrange(state, screen, action.Anchor, reserved, map);
            case "create_widget":
                WidgetLayout.ValidateDocument(action.Document);
                if (list.Count >= WidgetLayout.MaximumWidgets || list.Count(widget => widget.Kind == "custom") >= WidgetLayout.MaximumCustomWidgets)
                    throw new ArgumentException("桌面最多12个组件，其中最多6个自编组件。");
                var customIndex = 1;
                while (list.Any(widget => widget.Id == "custom-" + customIndex)) customIndex++;
                var customId = action.Target ?? "custom-" + customIndex;
                if (!IdPattern().IsMatch(customId) || !customId.StartsWith("custom-", StringComparison.Ordinal) || list.Any(widget => widget.Id == customId))
                    throw new ArgumentException("新组件需要未占用的custom-正整数身份。");
                list.Add(new(customId, "custom", screen.X + 20, screen.Y + 20, Document: action.Document));
                // A newly authored card always receives a usable non-overlapping position.
                return WidgetLayout.Arrange(state with { Widgets = [.. list] }, screen, action.Anchor, reserved, map);
            case "update_widget":
                WidgetLayout.ValidateDocument(action.Document);
                var updatedIndex = list.FindIndex(widget => widget.Id == action.Target && widget.Kind == "custom");
                if (updatedIndex < 0) throw new ArgumentException("没有找到要更新的自编组件。");
                list[updatedIndex] = list[updatedIndex] with { Document = action.Document };
                return WidgetLayout.Arrange(state with { Widgets = [.. list] }, screen, action.Anchor, reserved, map);
            case "configure_dock":
            case "apply_template":
            case "save_template":
            case "open_dock_item":
                DesktopLooks.ValidateAction(action);
                return state;
            case "undo":
            case "quit":
            case "restore_icons":
                return state;
            case "arrange_icons":
                if (action.Target is not ("left" or "right") || action.Anchor is not (null or "normal" or "compact" or "spacious"))
                    throw new ArgumentException("图标排列支持左侧或右侧，间距支持正常、紧凑或舒展。");
                return state;
            case "set_icons_visible":
                if (action.Enabled is null) throw new ArgumentException("需要明确显示或隐藏 macOS Finder 桌面图标。");
                return state;
            case "import_lrc":
                ValidateLrcPath(action.LrcPath); return state;
            case "open_website":
                ValidateUrl(action.Url); return state;
            case "open_app":
                if (action.App is null || !Apps.Contains(action.App)) throw new ArgumentException("只能打开已接入的软件。");
                return state;
            case "media_control":
                if (action.Target is not ("play_pause" or "next" or "previous")) throw new ArgumentException("音乐操作无效。");
                return state;
            case "set_lyrics_count":
            case "set_cat_count":
            case "set_clock_count":
                var kind = action.Kind == "set_lyrics_count" ? "lyrics" : action.Kind == "set_clock_count" ? "clock" : "cat";
                var max = kind == "lyrics" ? 4 : kind == "clock" ? 1 : 3;
                if (action.Count is null || action.Count < 0 || action.Count > max) throw new ArgumentException($"{(kind == "lyrics" ? "歌词" : kind == "clock" ? "时钟" : "小猫")}数量需要在 0–{max} 之间。");
                var existing = list.Where(x => x.Kind == kind).ToArray();
                foreach (var excess in existing.Skip(action.Count.Value)) list.Remove(excess);
                for (var n = existing.Length; n < action.Count; n++)
                {
                    var index = 1;
                    while (list.Any(x => x.Id == $"{kind}-{index}")) index++;
                    var basis = existing.FirstOrDefault();
                    var widget = basis is null ? new Widget($"{kind}-{index}", kind, screen.X + 36, screen.Y + 80) : basis with { Id = $"{kind}-{index}", X = basis.X + 380 * n };
                    if (kind == "clock") widget = widget with { X = screen.X + 36, Y = screen.Y + 36, FontSize = 44 };
                    if (kind == "cat")
                    {
                        var lyric = list.LastOrDefault(x => x.Kind == "lyrics");
                        if (lyric is not null) widget = widget with { X = lyric.X + Size(lyric).Width + 16, Y = lyric.Y };
                    }
                    list.Add(Clamp(widget, screen));
                }
                break;
            default:
                var targets = Resolve(list, action.Target);
                foreach (var widget in targets)
                {
                    Widget changed = widget;
                    switch (action.Kind)
                    {
                        case "remove_widget": list.Remove(widget); continue;
                        case "set_font":
                            if (action.FontSize is null || !double.IsFinite(action.FontSize.Value) || action.FontSize < 12 || action.FontSize > (widget.Kind == "clock" ? 56 : 38))
                                throw new ArgumentException("歌词字号支持 12–38，时钟字号支持 12–56。");
                            if (widget.Kind == "cat") throw new ArgumentException("小猫不使用文字字号。");
                            changed = widget with { FontSize = action.FontSize.Value }; break;
                        case "set_color":
                            if (action.Color is null || !ColorPattern().IsMatch(action.Color)) throw new ArgumentException("颜色需要使用 #RRGGBB。");
                            changed = widget with { Color = action.Color }; break;
                        case "set_appearance":
                            if (action.Anchor is not ("light" or "dark")) throw new ArgumentException("组件外观支持浅色或深色。");
                            changed = widget with { Appearance = action.Anchor }; break;
                        case "move_widget": changed = Move(widget, action, list, screen); break;
                    }
                    list[list.FindIndex(x => x.Id == widget.Id)] = Clamp(changed, screen);
                }
                break;
        }
        return state with { Revision = checked(state.Revision + 1), Widgets = [.. list] };
    }

    public static Uri ValidateUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort || !WebHosts.Contains(uri.IdnHost))
            throw new ArgumentException("第一版支持 Bilibili、网易云、GitHub、ChatGPT、Bing 和 Google 的 HTTPS 网页。");
        return uri;
    }

    public static void ValidateLrcPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || !string.Equals(Path.GetExtension(path), ".lrc", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请在这句话中写出本地 LRC 文件的完整路径。");
    }

    private static Widget[] Resolve(List<Widget> widgets, string? target)
    {
        var results = target switch
        {
            "all_lyrics" => widgets.Where(x => x.Kind == "lyrics").ToArray(),
            "all_cats" => widgets.Where(x => x.Kind == "cat").ToArray(),
            "all_widgets" => widgets.ToArray(),
            "last_created" => widgets.TakeLast(1).ToArray(),
            _ => widgets.Where(x => x.Id == target).ToArray()
        };
        if (results.Length == 0) throw new ArgumentException("没有找到要调整的组件，请先添加它。");
        return results;
    }

    private static Widget Move(Widget widget, DesktopAction action, List<Widget> list, ScreenArea screen)
    {
        var (w, h) = Size(widget);
        double x = widget.X, y = widget.Y;
        if (action.Anchor is "left_of" or "right_of" or "above" or "below")
        {
            var reference = list.FirstOrDefault(t => t.Id == action.Reference);
            if (reference is null || reference.Id == widget.Id) throw new ArgumentException("相邻定位需要另一个已存在的组件。");
            var (rw, rh) = Size(reference);
            (x, y) = action.Anchor switch
            {
                "left_of" => (reference.X - w - 16, reference.Y),
                "right_of" => (reference.X + rw + 16, reference.Y),
                "above" => (reference.X, reference.Y - h - 16),
                _ => (reference.X, reference.Y + rh + 16)
            };
        }
        else (x, y) = action.Anchor switch
        {
            "top_left" => (screen.X + 28, screen.Y + 28),
            "top_right" => (screen.X + screen.Width - w - 28, screen.Y + 28),
            "bottom_left" => (screen.X + 28, screen.Y + screen.Height - h - 28),
            "bottom_right" => (screen.X + screen.Width - w - 28, screen.Y + screen.Height - h - 28),
            "center" => (screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2),
            "absolute" when action.X is not null && action.Y is not null => (action.X.Value, action.Y.Value),
            "offset" when action.X is not null && action.Y is not null => (widget.X + action.X.Value, widget.Y + action.Y.Value),
            _ => throw new ArgumentException("组件位置没有说清楚。")
        };
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("组件坐标无效。");
        return widget with { X = x, Y = y };
    }
    private static Widget Clamp(Widget widget, ScreenArea screen)
    {
        var (w, h) = Size(widget);
        return widget with { X = Math.Clamp(widget.X, screen.X, screen.X + Math.Max(0, screen.Width - w)), Y = Math.Clamp(widget.Y, screen.Y, screen.Y + Math.Max(0, screen.Height - h)) };
    }
    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex ColorPattern();
    [GeneratedRegex("^(lyrics|cat|clock|custom)-[1-9][0-9]*$")] private static partial Regex IdPattern();
}
