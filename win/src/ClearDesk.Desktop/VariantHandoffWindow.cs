using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClearDesk.Desktop;

// A short-lived presentation frame, never an interactive app or desktop host.
// The real HWND can change allocation/parent beneath it without exposing a
// partially rebuilt software-rendered surface.
internal sealed class VariantHandoffWindow : Window
{
    internal VariantHandoffWindow(BitmapSource frame, Rect bounds)
    {
        Title = "Aurora transition";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Left = bounds.Left; Top = bounds.Top;
        Width = bounds.Width; Height = bounds.Height;
        Content = new Image { Source = frame, Stretch = Stretch.Fill, IsHitTestVisible = false };
        SourceInitialized += (_, _) =>
        {
            var disabled = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 3, ref disabled, sizeof(int));
        };
    }

    internal static BitmapSource Capture(FrameworkElement surface, Size size)
    {
        var dpi = VisualTreeHelper.GetDpi(surface);
        var visual = new DrawingVisual();
        var content = new Rect(6, 6, Math.Max(1, size.Width - 12), Math.Max(1, size.Height - 12));
        using (var drawing = visual.RenderOpen())
        {
            drawing.PushClip(new RectangleGeometry(content, 16, 16));
            drawing.DrawRectangle(new VisualBrush(surface), null, content);
            drawing.Pop();
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX),
            (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    internal static async Task WaitForPresentedFrameAsync(Window window, CancellationToken cancellation)
    {
        var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler? onRendering = null;
        onRendering = (_, _) =>
        {
            CompositionTarget.Rendering -= onRendering;
            // Rendering is raised before WPF submits the frame. Complete only
            // after that render pass, then wait for DWM's next presentation.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => rendered.TrySetResult()));
        };
        CompositionTarget.Rendering += onRendering;
        try
        {
            window.UpdateLayout();
            window.InvalidateVisual();
            await rendered.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellation);
            await Task.Run(() => Marshal.ThrowExceptionForHR(DwmFlush()), cancellation);
        }
        finally { CompositionTarget.Rendering -= onRendering; }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
}
