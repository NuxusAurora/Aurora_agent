using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClearDesk.Desktop;

// DWM owns the standard caption, buttons and resizing; only its palette changes.
internal static class NativeWindowTheme
{
    internal static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        if (window.WindowStyle != WindowStyle.None)
        {
            // Let DWM perform the OS minimize/restore transition, subject to
            // Windows accessibility preferences. No application animation.
            var transitionsDisabled = 0;
            _ = DwmSetWindowAttribute(handle, 3, ref transitionsDisabled, sizeof(int));
        }
        var dark = SystemParameters.HighContrast ? 0 : 1;
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        var caption = dark == 1 ? 0x00151515 : -1;
        var text = dark == 1 ? 0x00ECECEC : -1;
        var border = dark == 1 ? 0x00353535 : -1;
        _ = DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
