using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public sealed partial class DesktopLayer
{
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint flags);

    // WPF Popup defaults to TOPMOST. Keep this optional desktop surface immediately
    // above Explorer, so it follows Aurora without covering ordinary application windows.
    internal void BindPopup(Window owner, System.Windows.Controls.Primitives.Popup popup)
    {
        void PlacePopup(object? sender, EventArgs args)
        {
            if (!popup.IsOpen || popup.Child is null || PresentationSource.FromVisual(popup.Child) is not HwndSource source) return;
            var handle = source.Handle; var desktop = GetAncestor(_parent, 2);
            if (!IsWindow(handle) || !IsWindow(desktop)) return;
            const uint flags = 1 | 2 | 16 | 512; // retain position/size and activation/owner order
            if (IsStandalone(owner))
            {
                if (owner.Topmost)
                {
                    if (!SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, flags)) popup.IsOpen = false;
                    return;
                }
                if ((GetStyle(handle, -20).ToInt64() & 8) != 0 && !SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, flags))
                { popup.IsOpen = false; return; }
                var aboveOwner = GetWindow(new WindowInteropHelper(owner).Handle, 3);
                if (aboveOwner != handle && !SetWindowPos(handle, aboveOwner, 0, 0, 0, 0, flags)) popup.IsOpen = false;
                return;
            }
            if ((GetStyle(handle, -20).ToInt64() & 8) != 0 && !SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, flags))
            { popup.IsOpen = false; return; }
            var aboveDesktop = GetWindow(desktop, 3);
            if (aboveDesktop != handle && !SetWindowPos(handle, aboveDesktop, 0, 0, 0, 0, flags))
                popup.IsOpen = false;
        }
        popup.Opened += PlacePopup;
        CompositionTarget.Rendering += PlacePopup;
        owner.Closed += (_, _) => { popup.Opened -= PlacePopup; CompositionTarget.Rendering -= PlacePopup; };
    }
}
