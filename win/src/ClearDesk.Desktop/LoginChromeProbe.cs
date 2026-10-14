using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClearDesk.Desktop;

// Exercises native hit testing and the actual WPF animation clock, without account/network changes.
internal static class LoginChromeProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);

    internal static async Task CheckAsync(GatewayConnectionWindow dialog, string output, Action<bool, string> check)
    {
        dialog.Activate(); await Task.Delay(250); dialog.UpdateLayout();
        var handle = new WindowInteropHelper(dialog).Handle;
        int Hit(FrameworkElement element, Point point)
        {
            var screen = element.PointToScreen(point);
            var packed = unchecked((int)((uint)(ushort)(int)Math.Round(screen.X) | (uint)(ushort)(int)Math.Round(screen.Y) << 16));
            return SendMessage(handle, 0x0084, IntPtr.Zero, new IntPtr(packed)).ToInt32();
        }
        check(Hit(dialog.TitleBar, new(dialog.TitleBar.ActualWidth / 2, 20)) == 2, "title bar retains native caption drag and system menu hit testing");
        check(Hit(dialog.TitleBarClose, new(16, 16)) == 1, "caption close button remains a clickable client control");
        check(Hit(dialog.LoginAccount, new(dialog.LoginAccount.ActualWidth / 2, 18)) == 1, "login controls are outside the native drag region");
        CaptureNative(dialog, Path.Combine(output, "login-native.png"));
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth * scale), (int)Math.Ceiling(dialog.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render((Visual)dialog.Content); Save(bitmap, Path.Combine(output, $"login-{scale * 100:0}.png"));
        }
        var firstAngle = dialog.TitleMarkRotation.Angle; await Task.Delay(400);
        var secondAngle = dialog.TitleMarkRotation.Angle;
        check(SystemParameters.ClientAreaAnimation ? secondAngle > firstAngle : !dialog.TitleMarkRotation.HasAnimatedProperties,
            "visible title mark rotates when system motion is enabled and stays static otherwise");
        dialog.Hide(); await Task.Delay(100);
        check(!dialog.TitleMarkRotation.HasAnimatedProperties && dialog.TitleMarkRotation.Angle == 0, "hiding login window removes its animation clock");
        dialog.Show(); await Task.Delay(100);
        check(dialog.TitleMarkRotation.HasAnimatedProperties == SystemParameters.ClientAreaAnimation, "showing login window restores motion according to system settings");
        var frames = Path.Combine(output, "motion-frames"); Directory.CreateDirectory(frames);
        for (var frame = 0; frame < 40; frame++)
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.TitleBar.ActualWidth * 2), 88, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(dialog.TitleBar); Save(bitmap, Path.Combine(frames, $"{frame:000}.png"));
            await Task.Delay(100);
        }
        File.WriteAllText(Path.Combine(output, "login-chrome.json"), JsonSerializer.Serialize(new
        {
            system_motion_enabled = SystemParameters.ClientAreaAnimation,
            first_angle = firstAngle, second_angle = secondAngle,
            dpi_scale = VisualTreeHelper.GetDpi(dialog).DpiScaleX,
            width = dialog.ActualWidth, height = dialog.ActualHeight,
            native_capture = "login-native.png", rendered_scales = new[] { 100, 150, 200 }
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path); encoder.Save(file);
    }

    private static void CaptureNative(Window dialog, string path)
    {
        var handle = new WindowInteropHelper(dialog).Handle;
        if (!GetWindowRect(handle, out var rect)) throw new InvalidOperationException("Cannot read login window bounds.");
        var width = rect.Right - rect.Left; var height = rect.Bottom - rect.Top;
        var screen = GetDC(IntPtr.Zero); var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height); var previous = SelectObject(memory, bitmap);
        try
        {
            if (screen == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero || !BitBlt(memory, 0, 0, width, height, screen, rect.Left, rect.Top, 0x40CC0020))
                throw new InvalidOperationException("Cannot capture login window.");
            Save(Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), path);
        }
        finally { SelectObject(memory, previous); DeleteObject(bitmap); DeleteDC(memory); ReleaseDC(IntPtr.Zero, screen); }
    }
}
