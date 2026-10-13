using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal sealed class WindowsWallpaper : IWallpaperAdapter
{
    private Func<DesktopState>? _state;
    private Func<ScreenArea>? _screen;
    private Func<ScreenArea[]>? _reserved;
    internal void BindLayout(Func<DesktopState> state, Func<ScreenArea> screen, Func<ScreenArea[]> reserved)
    { _state = state; _screen = screen; _reserved = reserved; }
    public ToolImage Preview(string path)
    {
        Inspect(path); var source = Load(path); var size = 1280;
        while (true)
        {
            var ratio = Math.Min(1, (double)size / Math.Max(source.PixelWidth, source.PixelHeight));
            var resized = new TransformedBitmap(source, new ScaleTransform(ratio, ratio)); resized.Freeze();
            using var bytes = new MemoryStream();
            var encoder = new JpegBitmapEncoder { QualityLevel = 78 }; encoder.Frames.Add(BitmapFrame.Create(resized)); encoder.Save(bytes);
            if (bytes.Length <= 131072) return new("image/jpeg", Convert.ToBase64String(bytes.ToArray()), resized.PixelWidth, resized.PixelHeight);
            if (size <= 320) throw new InvalidDataException("图片缩略图超过传输限制。");
            size /= 2;
        }
    }
    public string Analyze(string path, string position) => Application.Current.Dispatcher.Invoke(() =>
    {
        if (_state is null || _screen is null) throw new InvalidOperationException("尚未接入当前组件布局。");
        var state = _state(); var screen = _screen(); var reserved = _reserved?.Invoke() ?? [];
        var map = Map(path, position, screen);
        object[] widgets = state.Widgets.Select(widget => (object)new { widget.Id, width = Actions.Size(widget).Width, height = Actions.Size(widget).Height }).ToArray();
        try
        {
            var arranged = WidgetLayout.Arrange(state, screen, "wallpaper", reserved, map);
            return JsonSerializer.Serialize(new { fits = true, widget_count = widgets.Length, widgets, screen, reserved,
                coverage = state.Widgets.Sum(widget => Actions.Size(widget).Width * Actions.Size(widget).Height) / (screen.Width * screen.Height),
                proposed = arranged.Widgets.Select(widget => new { widget.Id, widget.X, widget.Y }),
                detail_map = new { map.Columns, map.Rows, map.Costs }, note = "局部细节/颜色启发式，非主体识别；同时用view_image看图避开脸部和主要人物。" }, JsonData.Options);
        }
        catch (ArgumentException error) { return JsonSerializer.Serialize(new { fits = false, widget_count = widgets.Length, widgets, reason = error.Message }, JsonData.Options); }
    });
    private static BitmapSource Load(string path)
    {
        using var stream = File.OpenRead(path);
        var bitmap = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]; bitmap.Freeze(); return bitmap;
    }
    internal static WidgetLayoutMap Map(string path, string position, ScreenArea screen)
    {
        new WindowsWallpaper().Inspect(path);
        var image = Load(path); var small = new TransformedBitmap(image, new ScaleTransform(192.0 / image.PixelWidth, 108.0 / image.PixelHeight));
        var sample = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0); sample.Freeze();
        var pixels = new byte[sample.PixelWidth * sample.PixelHeight * 4]; sample.CopyPixels(pixels, sample.PixelWidth * 4, 0);
        var sx = screen.Width / image.PixelWidth; var sy = screen.Height / image.PixelHeight;
        var scale = position == "fit" ? Math.Min(sx, sy) : position == "center" ? 1 : Math.Max(sx, sy);
        var width = position == "stretch" ? screen.Width : image.PixelWidth * scale;
        var height = position == "stretch" ? screen.Height : image.PixelHeight * scale;
        var offsetX = (screen.Width - width) / 2; var offsetY = (screen.Height - height) / 2;
        const int columns = 32, rows = 18; var costs = new double[columns * rows];
        for (var y = 0; y < rows; y++) for (var x = 0; x < columns; x++)
        {
            double sum = 0, square = 0, saturation = 0, edge = 0, previous = 0; var n = 0;
            for (var dy = 0; dy < 5; dy++) for (var dx = 0; dx < 5; dx++)
            {
                var ix = ((x + (dx + 0.5) / 5) / columns * screen.Width - offsetX) / width;
                var iy = ((y + (dy + 0.5) / 5) / rows * screen.Height - offsetY) / height;
                if (ix < 0 || ix >= 1 || iy < 0 || iy >= 1) { n++; continue; }
                var at = ((int)(iy * sample.PixelHeight) * sample.PixelWidth + (int)(ix * sample.PixelWidth)) * 4;
                var b = pixels[at] / 255.0; var g = pixels[at + 1] / 255.0; var r = pixels[at + 2] / 255.0;
                var luminance = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                sum += luminance; square += luminance * luminance;
                saturation += Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                if (dx > 0) edge += Math.Abs(luminance - previous);
                previous = luminance; n++;
            }
            costs[y * columns + x] = Math.Round(Math.Max(0, square / n - Math.Pow(sum / n, 2)) * 8 + edge / n * 3 + saturation / n * 0.3 +
                0.04 * (1 - Math.Abs((x + 0.5) / columns * 2 - 1)), 4);
        }
        return new(screen, columns, rows, costs);
    }
    internal static WidgetLayoutMap? CurrentLayout(ScreenArea screen)
    {
        try
        {
            var snapshot = Capture(); var path = snapshot.Monitors.Values.FirstOrDefault(File.Exists);
            return path is null ? null : Map(path, snapshot.Position switch { 0 => "center", 2 => "stretch", 3 => "fit", _ => "fill" }, screen);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or COMException or ArgumentException) { return null; }
    }
    public ImageInformation Inspect(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length is < 16 or > 20 * 1024 * 1024) throw new InvalidDataException("图片文件为空或超过20MiB。");
        using var stream = File.OpenRead(path);
        try
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            var format = decoder is PngBitmapDecoder ? "png" : decoder is JpegBitmapDecoder ? "jpeg" : throw new InvalidDataException("仅支持PNG和JPEG图片。");
            var frame = decoder.Frames[0];
            if (frame.PixelWidth < 1 || frame.PixelHeight < 1 || (long)frame.PixelWidth * frame.PixelHeight > 32_000_000)
                throw new InvalidDataException("图片像素超过3200万或尺寸无效。");
            var stride = checked((frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8);
            frame.CopyPixels(new byte[checked(stride * frame.PixelHeight)], stride, 0);
            return new(frame.PixelWidth, frame.PixelHeight, format);
        }
        catch (Exception error) when (error is NotSupportedException or FileFormatException or ArgumentException or OverflowException)
        { throw new InvalidDataException("图片无法完整解码。", error); }
    }
    public async Task<string> SetAsync(string path, string position, CancellationToken cancellation)
    {
        Inspect(path);
        var mode = position switch { "center" => 0, "stretch" => 2, "fit" => 3, "fill" => 4, "span" => 5, _ => throw new ArgumentException("壁纸适配方式无效。") };
        return await await Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            var api = Open();
            try
            {
                var before = Capture(api);
                try
                {
                    api.SetPosition(mode); api.SetWallpaper(null, path);
                    cancellation.ThrowIfCancellationRequested();
                    var observed = Capture(api);
                    var deadline = DateTime.UtcNow.AddSeconds(3);
                    while ((observed.Position != mode || observed.Monitors.Count == 0 || observed.Monitors.Values.Any(current => !string.Equals(current, path, StringComparison.OrdinalIgnoreCase))) && DateTime.UtcNow < deadline)
                    { await Task.Delay(100, cancellation); observed = Capture(api); }
                    if (observed.Position != mode || observed.Monitors.Count == 0 || observed.Monitors.Values.Any(current => !string.Equals(current, path, StringComparison.OrdinalIgnoreCase)))
                        throw new IOException("Windows壁纸读回与目标不一致。");
                    return JsonSerializer.Serialize(new { path, position, monitors = observed.Monitors.Count, verified = true });
                }
                catch (Exception error)
                {
                    try { Restore(api, before); }
                    catch (Exception rollback) { throw new IOException("壁纸操作失败，原壁纸恢复也失败，请在Windows设置中检查。", new AggregateException(error, rollback)); }
                    throw;
                }
            }
            finally { Marshal.FinalReleaseComObject(api); }
        });
    }
    internal sealed record Snapshot(int Position, Dictionary<string, string> Monitors);
    internal static Snapshot Capture()
    {
        var api = Open(); try { return Capture(api); } finally { Marshal.FinalReleaseComObject(api); }
    }
    internal static void Restore(Snapshot snapshot)
    {
        var api = Open(); try { Restore(api, snapshot); } finally { Marshal.FinalReleaseComObject(api); }
    }
    private static Snapshot Capture(IDesktopWallpaper api)
    {
        var count = api.GetMonitorDevicePathCount(); var monitors = new Dictionary<string, string>();
        for (uint index = 0; index < count; index++) { var id = api.GetMonitorDevicePathAt(index); monitors.Add(id, api.GetWallpaper(id)); }
        return new(api.GetPosition(), monitors);
    }
    private static void Restore(IDesktopWallpaper api, Snapshot snapshot)
    {
        api.SetPosition(snapshot.Position);
        foreach (var (id, path) in snapshot.Monitors) api.SetWallpaper(id, path);
        var restored = Capture(api);
        if (restored.Position != snapshot.Position || snapshot.Monitors.Any(entry => !restored.Monitors.TryGetValue(entry.Key, out var current) || !string.Equals(current, entry.Value, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("原壁纸未完全恢复。");
    }
    private static IDesktopWallpaper Open() => (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!)!;
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RectNative rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [StructLayout(LayoutKind.Sequential)] private struct RectNative { public int Left, Top, Right, Bottom; }
}
