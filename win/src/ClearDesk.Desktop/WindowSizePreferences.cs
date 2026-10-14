using System.IO;
using System.Text.Json;
using System.Windows;

namespace ClearDesk.Desktop;

// User-owned presentation size; ratios adapt independently to DPI and desktop changes.
internal sealed class WindowSizePreferences
{
    private sealed record Ratios(double Width, double Height);
    private readonly string _path;
    private Ratios _ratios = new(1, 1);
    internal WindowSizePreferences(string dataRoot, string name)
    {
        _path = Path.Combine(dataRoot, name + "-size.json");
        if (!File.Exists(_path)) return;
        try
        {
            var value = JsonSerializer.Deserialize<Ratios>(File.ReadAllText(_path));
            if (value is not null && double.IsFinite(value.Width) && double.IsFinite(value.Height) && value.Width is > 0 and <= 1 && value.Height is > 0 and <= 1)
                _ratios = value;
        }
        catch (Exception error) when (error is IOException or JsonException) { }
    }
    internal Size For(Rect area, double minWidth = 360, double minHeight = 240)
    {
        var maxWidth = Math.Max(100, area.Width); var maxHeight = Math.Max(100, area.Height);
        return new(Math.Clamp(area.Width * _ratios.Width, Math.Min(minWidth, maxWidth), maxWidth),
            Math.Clamp(area.Height * _ratios.Height, Math.Min(minHeight, maxHeight), maxHeight));
    }
    internal void Save(Size size, Rect area)
    {
        var candidate = new Ratios(size.Width / area.Width, size.Height / area.Height);
        if (!double.IsFinite(candidate.Width) || !double.IsFinite(candidate.Height) || candidate.Width is <= 0 or > 1 || candidate.Height is <= 0 or > 1)
            throw new ArgumentException("窗口尺寸超出桌面范围。");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!); var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(candidate)); File.Move(temp, _path, true); _ratios = candidate; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
