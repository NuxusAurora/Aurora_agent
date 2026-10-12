using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ClearDesk.Desktop;

internal sealed record DockIcon(string Item, string Name, bool Available, BitmapSource? Image);
internal sealed class DockIcons
{
    private readonly Task<DockIcon[]> _icons = Task.Run(() =>
    {
        var initialized = CoInitializeEx(IntPtr.Zero, 0);
        if (initialized < 0) Marshal.ThrowExceptionForHR(initialized);
        try { return ClearDesk.Core.DockSettings.AllowedItems.Select(Read).ToArray(); }
        finally { CoUninitialize(); }
    });
    public Task<DockIcon[]> LoadAsync(CancellationToken cancellation) => _icons.WaitAsync(cancellation);
    private static DockIcon Read(string item)
    {
        if (item == "bilibili") return new(item, "B 站", true, null);
        var name = item == "cloudmusic" ? "网易云" : AppCatalog.AppName(item);
        string path;
        try { path = AppCatalog.FindApp(item); }
        catch (InvalidOperationException) { return new(item, name, false, null); }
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
