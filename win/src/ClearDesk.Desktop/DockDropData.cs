using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace ClearDesk.Desktop;

internal static class DockDropData
{
    internal const string ItemFormat = "ClearDesk.DockItem";
    private const string ShellFormat = "Shell IDList Array";
    private static readonly Dictionary<string, string> ShellItems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"] = "此电脑",
        ["::{645FF040-5081-101B-9F08-00AA002F954E}"] = "回收站",
        ["::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"] = "网络"
    };
    internal static string? ShellName(string? target) => target is not null && ShellItems.TryGetValue(target, out var name) ? name : null;
    internal static string NormalizeShell(string target) => ShellItems.Keys.Single(item => item.Equals(target, StringComparison.OrdinalIgnoreCase));
    internal static bool Supports(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(ShellFormat);
    internal static string[] Read(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files) return [.. files];
        if (!data.GetDataPresent(ShellFormat) || data.GetData(ShellFormat) is not MemoryStream stream || stream.Length is < 8 or > 1_048_576) throw new ArgumentException("这个桌面图标暂时不能拖入底栏。");
        var bytes = stream.ToArray(); var count = BitConverter.ToUInt32(bytes, 0);
        if (count is < 1 or > 12 || bytes.Length < 4 + (count + 1) * 4) throw new ArgumentException("桌面拖动数据不可用。");
        byte[] Pidl(int index)
        {
            var offset = BitConverter.ToUInt32(bytes, 4 + index * 4);
            if (offset < 4 + (count + 1) * 4 || offset >= bytes.Length) throw new ArgumentException("桌面拖动身份不可用。");
            var end = (int)offset;
            while (end + 2 <= bytes.Length)
            {
                var size = BitConverter.ToUInt16(bytes, end);
                if (size == 0 && end + 2 - offset <= 65_536) return bytes[(int)offset..(end + 2)];
                if (size < 2 || end + size > bytes.Length) break;
                end += size;
            }
            throw new ArgumentException("桌面拖动身份不完整。");
        }
        var parent = Pidl(0); var result = new List<string>();
        for (var index = 1; index <= count; index++)
        {
            var child = Pidl(index); byte[] absolute = [.. parent[..^2], .. child];
            if (absolute.Length > 65_536) throw new ArgumentException("桌面拖动身份过长。");
            var pidl = Marshal.AllocCoTaskMem(absolute.Length); IntPtr text = IntPtr.Zero;
            try
            {
                Marshal.Copy(absolute, 0, pidl, absolute.Length);
                Marshal.ThrowExceptionForHR(SHGetNameFromIDList(pidl, 0x80028000, out text));
                result.Add(Marshal.PtrToStringUni(text) ?? throw new ArgumentException("桌面入口名称不可用。"));
            }
            finally { if (text != IntPtr.Zero) Marshal.FreeCoTaskMem(text); Marshal.FreeCoTaskMem(pidl); }
        }
        return [.. result];
    }
    [DllImport("shell32.dll")] private static extern int SHGetNameFromIDList(IntPtr pidl, uint name, out IntPtr text);
}
