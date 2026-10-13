namespace ClearDesk.Core;

// Physical coordinates supplied by the platform adapter. No desktop identity or
// operating-system state is owned by this deterministic layout calculation.
public readonly record struct IconPoint(int X, int Y);
public readonly record struct IconRect(int X, int Y, int Width, int Height)
{
    public int Right => checked(X + Width);
    public int Bottom => checked(Y + Height);
    public bool Contains(IconPoint point) => point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
    public bool Intersects(IconRect other) => X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
}

public static class IconGrid
{
    public static IconPoint[] Arrange(int count, IconRect area, IconPoint cell, string side, IReadOnlyList<IconRect> obstacles)
    {
        if (count is < 0 or > 10000 || area.Width <= 0 || area.Height <= 0 || cell.X <= 0 || cell.Y <= 0 || side is not ("left" or "right"))
            throw new ArgumentException("图标布局参数不可用。");
        var points = new List<IconPoint>();
        for (var column = 0; column < area.Width / cell.X && points.Count < count; column++)
        {
            var x = side == "left" ? area.X + column * cell.X : area.Right - (column + 1) * cell.X;
            for (var row = 0; row < area.Height / cell.Y && points.Count < count; row++)
            {
                var y = area.Y + row * cell.Y;
                if (obstacles.Any(obstacle => obstacle.Intersects(new(x, y, cell.X, cell.Y)))) continue;
                points.Add(new(x, y));
            }
        }
        if (points.Count != count) throw new ArgumentException("桌面空间不足，无法在避开小组件的同时排列全部图标；可尝试紧凑排列。");
        return [.. points];
    }
}
