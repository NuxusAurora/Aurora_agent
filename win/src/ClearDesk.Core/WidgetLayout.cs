namespace ClearDesk.Core;

public sealed record WidgetLayoutMap(ScreenArea Area, int Columns, int Rows, double[] Costs)
{
    public double Score(ScreenArea rectangle)
    {
        var left = Math.Clamp((int)((rectangle.X - Area.X) / Area.Width * Columns), 0, Columns - 1);
        var top = Math.Clamp((int)((rectangle.Y - Area.Y) / Area.Height * Rows), 0, Rows - 1);
        var right = Math.Clamp((int)Math.Ceiling((rectangle.X + rectangle.Width - Area.X) / Area.Width * Columns), left + 1, Columns);
        var bottom = Math.Clamp((int)Math.Ceiling((rectangle.Y + rectangle.Height - Area.Y) / Area.Height * Rows), top + 1, Rows);
        double total = 0;
        for (var y = top; y < bottom; y++) for (var x = left; x < right; x++) total += Costs[y * Columns + x];
        return total / ((right - left) * (bottom - top));
    }
    public void Validate()
    {
        if (Columns is < 1 or > 64 || Rows is < 1 or > 64 || Costs is null || Costs.Length != Columns * Rows || Costs.Any(cost => !double.IsFinite(cost) || cost < 0) ||
            !double.IsFinite(Area.X) || !double.IsFinite(Area.Y) || !double.IsFinite(Area.Width) || !double.IsFinite(Area.Height) || Area.Width <= 0 || Area.Height <= 0)
            throw new ArgumentException("壁纸排版分析无效。");
    }
}

// Pure geometry: no desktop windows, hidden handles, storage, or browser state.
public static class WidgetLayout
{
    public const int MaximumWidgets = 12;
    public const int MaximumCustomWidgets = 6;
    public static void ValidateDocument(WidgetDocument? document)
    {
        if (document is null || string.IsNullOrWhiteSpace(document.Title) || document.Title.Length > 60 || document.Title.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(document.Html) || document.Html.Length > 24000 || document.Html.Contains('\0') ||
            !double.IsFinite(document.Width) || !double.IsFinite(document.Height) || document.Width is < 160 or > 800 || document.Height is < 100 or > 800)
            throw new ArgumentException("自定义组件需要1–60字名称、最多24000字符HTML，以及160–800宽/100–800高。");
    }
    public static DesktopState Arrange(DesktopState state, ScreenArea screen, string? side, IReadOnlyList<ScreenArea>? reserved = null, WidgetLayoutMap? map = null)
    {
        if (side is not (null or "left" or "right" or "grid" or "wallpaper")) throw new ArgumentException("组件排列支持left、right、grid或wallpaper。");
        map?.Validate();
        var useWallpaper = map is not null && side is (null or "wallpaper");
        var preferCorners = side is null or "wallpaper";
        const double margin = 20, gap = 16, step = 16;
        var occupied = (reserved ?? []).ToList();
        if (occupied.Any(rect => !double.IsFinite(rect.X) || !double.IsFinite(rect.Y) || !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) || rect.Width < 0 || rect.Height < 0))
            throw new ArgumentException("避让区域无效。");
        var arranged = new Dictionary<string, Widget>();
        // Larger cards go first so smaller cards fill remaining gaps; identity/order stays stable.
        foreach (var widget in state.Widgets.OrderByDescending(widget => Actions.Size(widget).Height * Actions.Size(widget).Width))
        {
            var (width, height) = Actions.Size(widget);
            var xs = new List<double>();
            var first = screen.X + margin; var last = screen.X + screen.Width - margin - width;
            for (var x = first; x <= last; x += step) xs.Add(x);
            if (last >= first && !xs.Contains(last)) xs.Add(last);
            IEnumerable<double> order = side is null or "right" ? xs.OrderDescending() : side == "grid" ? xs.OrderBy(x => Math.Abs(x - (first + last) / 2)) : xs;
            Widget? placed = null;
            var bestScore = double.MaxValue;
            for (var y = screen.Y + margin; y + height <= screen.Y + screen.Height - margin && (placed is null || preferCorners); y += step)
                foreach (var x in order)
                    if (occupied.All(rect => x + width + gap <= rect.X || x >= rect.X + rect.Width + gap || y + height + gap <= rect.Y || y >= rect.Y + rect.Height + gap))
                    {
                        // Prefer the upper corners, then extend down the edges. Wallpaper
                        // complexity can select a quieter corner without pulling cards to the center.
                        var wallpaperCost = useWallpaper ? map!.Score(new(x, y, width, height)) : 0;
                        var score = preferCorners
                            ? (y - screen.Y - margin) / screen.Height + 4 * Math.Min(x - first, last - x) / screen.Width
                                + 0.15 * (wallpaperCost / (1 + wallpaperCost))
                            : 0;
                        if (score < bestScore) { placed = widget with { X = x, Y = y }; bestScore = score; }
                        if (!preferCorners) break;
                    }
            if (placed is null) throw new ArgumentException("屏幕剩余空间不足，未改变布局；请缩小或移除一些组件。");
            arranged.Add(widget.Id, placed); occupied.Add(new(placed.X, placed.Y, width, height));
        }
        return state with { Widgets = state.Widgets.Select(widget => arranged[widget.Id]).ToArray(), Revision = checked(state.Revision + 1) };
    }
}
