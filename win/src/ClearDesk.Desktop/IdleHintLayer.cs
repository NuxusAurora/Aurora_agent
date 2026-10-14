using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClearDesk.Desktop;

// Match the owner's native layer; a desktop hint must not cover normal apps.
internal static class IdleHintLayer
{
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

    internal static bool Place(Window owner, FrameworkElement bubble)
    {
        if (PresentationSource.FromVisual(bubble) is not HwndSource source) return false;
        var root = GetAncestor(new WindowInteropHelper(owner).Handle, 2);
        if (root == IntPtr.Zero) return false;
        const uint flags = 1 | 2 | 16 | 512;
        var handle = source.Handle;
        if ((DesktopLayer.GetStyle(handle, -20).ToInt64() & 8) != 0
            && !SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, flags)) return false;
        var aboveOwner = GetWindow(root, 3);
        return aboveOwner == handle || SetWindowPos(handle, aboveOwner, 0, 0, 0, 0, flags);
    }
}
