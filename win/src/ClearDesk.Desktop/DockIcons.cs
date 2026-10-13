using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ClearDesk.Desktop;

internal sealed record DockIcon(string Item, string Name, bool Available, BitmapSource? Image);
internal sealed class DockIcons(DockEntries? entries = null)
{
    public Task<DockIcon[]> LoadAsync(string[] items, CancellationToken cancellation) => Task.Run(() =>
    {
        var initialized = CoInitializeEx(IntPtr.Zero, 0);
        if (initialized < 0) Marshal.ThrowExceptionForHR(initialized);
        // Apply runs on configuration changes, not animation frames. Re-read the
        // shell so a missing installation or replaced icon cannot stay cached.
        try { return items.Select(Read).ToArray(); }
        finally { CoUninitialize(); }
    }).WaitAsync(cancellation);
    private DockIcon Read(string item)
    {
        if (item == "bilibili") return new(item, "B 站", true, null);
        var name = item == "cloudmusic" ? "网易云" : AppCatalog.AppName(item);
        string path;
        try
        {
            if (ClearDesk.Core.DockSettings.AllowedItems.Contains(item)) path = AppCatalog.FindApp(item);
            else { var entry = entries?.Resolve(item) ?? throw new InvalidOperationException("未登记入口。"); name = entry.Name; path = entries!.LaunchTarget(item); }
        }
        catch (InvalidOperationException) { return new(item, name, false, null); }
        catch (ArgumentException) { return new(item, "桌面入口", false, null); }
        catch (System.IO.IOException) { return new(item, name, false, null); }
        object? factory = null; IntPtr bitmap = IntPtr.Zero;
        try
        {
            var id = typeof(IImageFactory).GUID;
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out factory));
            Marshal.ThrowExceptionForHR(((IImageFactory)factory).GetImage(new() { X = 128, Y = 128 }, 5, out bitmap));
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze(); return new(item, name, true, image);
        }
        catch (COMException) { return new(item, name, true, null); }
        finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (factory is not null && Marshal.IsComObject(factory)) Marshal.FinalReleaseComObject(factory); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Size { public int X, Y; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory { [PreserveSig] int GetImage(Size size, uint flags, out IntPtr bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out object factory);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint options);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
}
