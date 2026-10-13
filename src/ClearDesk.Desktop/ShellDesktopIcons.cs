using System.Runtime.InteropServices;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed record DesktopIcon(string Identity, string Name, IconPoint Position);
internal sealed record IconScene(DesktopIcon[] Icons, IconRect Monitor, IconRect WorkArea, IconPoint Origin, IconPoint Spacing, uint Dpi, uint FolderFlags, uint ViewOptions);
internal sealed record IconPlacement(string Identity, IconPoint Position);
internal interface IDesktopIconView : IDisposable
{
    IconScene Read();
    void SetOptions(uint folderFlags, uint viewOptions);
    void Position(IconPlacement[] placements);
    bool ReadVisible();
    void SetVisible(bool visible);
}

// Uses the supported Shell folder view, never cross-process ListView messages.
// All calls are made on the application's STA dispatcher. Each operation owns
// its RCWs and PIDLs, and releases them before returning to the caller.
internal sealed class ShellDesktopIcons : IDesktopIconView
{
    private readonly List<object> _objects = [];
    private readonly Dictionary<string, IntPtr> _items = [];
    private readonly IFolderView2 _view;
    private readonly IFolderViewOptions _options;
    private readonly IntPtr _handle;

    public static ShellDesktopIcons Open() => new();
    private ShellDesktopIcons()
    {
        try
        {
            dynamic shell = Keep(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!);
            dynamic windows = Keep((object)shell.Windows());
            var hwnd = 0;
            object dispatch = Keep((object)windows.FindWindowSW(Type.Missing, Type.Missing, 8, ref hwnd, 1));
            var service = new Guid("4c96be40-915c-11cf-99d3-00aa004ae837");
            var browserId = typeof(IShellBrowser).GUID;
            Check(((IComServiceProvider)dispatch).QueryService(ref service, ref browserId, out var browser));
            Keep(browser);
            Check(((IShellBrowser)browser).QueryActiveShellView(out var view));
            Keep(view);
            _view = (IFolderView2)view;
            _options = (IFolderViewOptions)view;
            Check(((IShellView)view).GetWindow(out _handle));
            if (_handle == IntPtr.Zero) throw new InvalidOperationException("没有找到 Windows 桌面图标视图。");
        }
        catch { Dispose(); throw; }
    }
    private object Keep(object value) { if (!_objects.Contains(value, ReferenceEqualityComparer.Instance)) _objects.Add(value); return value; }
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    public bool ReadVisible()
    {
        Check(_view.GetCurrentFolderFlags(out var flags));
        return (flags & 0x1000) == 0; // FWF_NOICONS is the actual desktop view flag.
    }
    public void SetVisible(bool visible) => Check(_view.SetCurrentFolderFlags(0x1000, visible ? 0u : 0x1000u));
    public IconScene Read()
    {
        FreeItems();
        Check(_view.ItemCount(2, out var count));
        if (count is < 0 or > 10000) throw new InvalidOperationException("桌面图标数量超出支持范围。");
        var icons = new List<DesktopIcon>();
        for (var index = 0; index < count; index++)
        {
            Check(_view.Item(index, out var pidl));
            try
            {
                var length = ILGetSize(pidl);
                if (pidl == IntPtr.Zero || length is < 2 or > 65536) throw new InvalidOperationException("桌面图标身份无效。");
                var bytes = new byte[length]; Marshal.Copy(pidl, bytes, 0, bytes.Length);
                var identity = Convert.ToBase64String(bytes);
                Check(_view.GetItemPosition(pidl, out var position));
                Check(SHGetNameFromIDList(pidl, 0, out var namePointer));
                string name;
                try { name = Marshal.PtrToStringUni(namePointer) ?? "图标"; }
                finally { Marshal.FreeCoTaskMem(namePointer); }
                _items.Add(identity, pidl); pidl = IntPtr.Zero;
                icons.Add(new(identity, name, new(position.X, position.Y)));
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }
        Check(_view.GetCurrentFolderFlags(out var flags));
        Check(_options.GetFolderViewOptions(out var options));
        var spacing = new Point(); Check(_view.GetSpacing(ref spacing));
        var origin = new Point();
        if (!ClientToScreen(_handle, ref origin)) throw new InvalidOperationException("无法读取桌面坐标。");
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(new Point(), 1), ref monitor)) throw new InvalidOperationException("无法读取主屏幕范围。");
        IconRect Local(Rectangle rect) => new(rect.Left - origin.X, rect.Top - origin.Y, rect.Right - rect.Left, rect.Bottom - rect.Top);
        return new([.. icons], Local(monitor.Monitor), Local(monitor.Work), new(origin.X, origin.Y), new(spacing.X, spacing.Y), GetDpiForWindow(_handle), flags, options);
    }
    public void SetOptions(uint folderFlags, uint viewOptions)
    {
        Check(_options.GetFolderViewOptions(out var before));
        if ((before & 2) != (viewOptions & 2))
        {
            var result = _options.SetFolderViewOptions(2, viewOptions & 2);
            // The Windows 11 desktop reports Vista layout but returns E_NOTIMPL
            // for changing FVO_CUSTOMPOSITION. Keep that existing layout. Only
            // this optional setter may be unsupported; folder flags and every
            // requested position must still succeed and be read back exactly.
            if (result == unchecked((int)0x80004001) && (before & 1) != 0)
            {
                Check(_options.GetFolderViewOptions(out var after));
                if (after != before) Check(result);
            }
            else
            {
                Check(result);
                Check(_options.GetFolderViewOptions(out var after));
                if ((after & 2) != (viewOptions & 2)) throw new InvalidOperationException("Windows 未保留自定义图标位置选项。");
            }
        }
        Check(_view.SetCurrentFolderFlags(5, folderFlags & 5));
        Check(_view.GetCurrentFolderFlags(out var current));
        if ((current & 5) != (folderFlags & 5)) throw new InvalidOperationException("Windows 未接受图标排列选项。");
    }
    public void Position(IconPlacement[] placements)
    {
        if (placements.Length == 0) return;
        var pidls = placements.Select(item => _items.TryGetValue(item.Identity, out var pidl) ? pidl : throw new InvalidOperationException("整理期间桌面图标发生变化，请重新发送指令。")).ToArray();
        var points = placements.Select(item => new Point { X = item.Position.X, Y = item.Position.Y }).ToArray();
        Check(_view.SelectAndPositionItems((uint)placements.Length, pidls, points, 0xC0000080));
    }
    private void FreeItems() { foreach (var pidl in _items.Values) Marshal.FreeCoTaskMem(pidl); _items.Clear(); }
    public void Dispose()
    {
        FreeItems();
        foreach (var value in _objects.AsEnumerable().Reverse()) if (Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        _objects.Clear();
    }

    internal static IconRect? Bounds(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect)) return null;
        return new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rectangle Monitor, Work; public uint Flags; }
    [DllImport("shell32.dll")] private static extern uint ILGetSize(IntPtr pidl);
    [DllImport("shell32.dll")] private static extern int SHGetNameFromIDList(IntPtr pidl, uint format, out IntPtr name);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rectangle rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IComServiceProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object value); }
    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView { [PreserveSig] int GetWindow(out IntPtr window); [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enter); }
    // Vtable prefixes are declared in SDK order, including inherited methods.
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enter);
        [PreserveSig] int InsertMenusSB(IntPtr menu, IntPtr widths);
        [PreserveSig] int SetMenuSB(IntPtr menu, IntPtr descriptor, IntPtr window);
        [PreserveSig] int RemoveMenusSB(IntPtr menu);
        [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool enabled);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort id);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
        [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
        [PreserveSig] int GetControlWindow(uint id, out IntPtr window);
        [PreserveSig] int SendControlMsg(uint id, uint message, IntPtr wparam, IntPtr lparam, out IntPtr result);
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object view);
    }
    [ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView2
    {
        [PreserveSig] int GetCurrentViewMode(out uint mode);
        [PreserveSig] int SetCurrentViewMode(uint mode);
        [PreserveSig] int GetFolder(ref Guid id, out IntPtr folder);
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        [PreserveSig] int Items(uint flags, ref Guid id, out IntPtr items);
        [PreserveSig] int GetSelectionMarkedItem(out int index);
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl, out Point point);
        [PreserveSig] int GetSpacing(ref Point point);
        [PreserveSig] int GetDefaultSpacing(out Point point);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int index, uint flags);
        [PreserveSig] int SelectAndPositionItems(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Point[] points, uint flags);
        [PreserveSig] int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool ascending);
        [PreserveSig] int GetGroupBy(IntPtr key, IntPtr ascending);
        [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr key, IntPtr variant);
        [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr key, IntPtr variant);
        [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
        [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
        [PreserveSig] int SetText(uint type, [MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
        [PreserveSig] int GetCurrentFolderFlags(out uint flags);
    }
    [ComImport, Guid("3cc974d2-b302-4d36-ad3e-06d93f695d3f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderViewOptions { [PreserveSig] int SetFolderViewOptions(uint mask, uint flags); [PreserveSig] int GetFolderViewOptions(out uint flags); }
}
