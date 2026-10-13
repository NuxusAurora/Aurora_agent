using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal static class DockIconProbe
{
    internal static async Task RunAsync(string output, DockHost dock, DesktopLookService looks)
    {
        Directory.CreateDirectory(output);
        try
        {
            await dock.Ready;
            var before = dock.Window!.Icons.Single(icon => icon.Item == "cloudmusic");
            if (!before.Available || before.Image is null) throw new InvalidOperationException("网易云原生图标没有读取成功。");
            looks.Configure(new("configure_dock"), default);
            await dock.Ready;
            var after = dock.Window!.Icons.Single(icon => icon.Item == "cloudmusic");
            if (!after.Available || after.Image is null || ReferenceEquals(before.Image, after.Image))
                throw new InvalidOperationException("底栏配置后仍返回缓存图标，没有重新提取。");
            await dock.Window.Dispatcher.InvokeAsync(dock.Window.UpdateLayout, System.Windows.Threading.DispatcherPriority.Render);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dock.Window.ActualWidth), (int)Math.Ceiling(dock.Window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(dock.Window);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(output, "dock.png"))) encoder.Save(file);
            File.WriteAllText(Path.Combine(output, "dock-icons.json"), JsonSerializer.Serialize(new
            {
                native_image_read = true, refreshed = true,
                icons = dock.Window.Icons.Select(icon => new { icon.Item, icon.Available, image = icon.Image is not null }),
                native = DesktopLayer.Verify(dock.Window)
            }, JsonData.Options));
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
