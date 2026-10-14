using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ClearDesk.Desktop;

internal sealed record RecentApplication(string Name, string Target, string Application, DateTimeOffset LastUsed);

// Read-only, current-user launch evidence. Unknown record versions are skipped.
internal static class RecentApplications
{
    internal static string Rot13(string text) => new(text.Select(c => c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) :
        c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c).ToArray());
    internal static DateTimeOffset? Timestamp(byte[] bytes, int version)
    {
        if (version != 5 || bytes.Length != 72 || BitConverter.ToUInt32(bytes, 4) == 0) return null;
        try { var value = DateTimeOffset.FromFileTime(BitConverter.ToInt64(bytes, 60)); return value.Year >= 2009 && value <= DateTimeOffset.UtcNow.AddMinutes(5) ? value : null; }
        catch (ArgumentOutOfRangeException) { return null; }
    }
    internal static RecentApplication[] Select(IEnumerable<RecentApplication> observed) => observed
        .OrderByDescending(app => app.LastUsed).DistinctBy(app => app.Application, StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
    internal static RecentApplication[] Read(CancellationToken cancellation)
    {
        var result = new List<RecentApplication>();
        using var userAssist = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
        if (userAssist is null) return [];
        var inspected = 0;
        foreach (var bucket in userAssist.GetSubKeyNames())
        {
            using var key = userAssist.OpenSubKey(bucket);
            using var count = key?.OpenSubKey("Count");
            if (key?.GetValue("Version") is not int version || count is null) continue;
            foreach (var encoded in count.GetValueNames())
            {
                cancellation.ThrowIfCancellationRequested();
                if (++inspected > 4096) return Select(result);
                if (count.GetValue(encoded) is not byte[] bytes || Timestamp(bytes, version) is not { } used) continue;
                try
                {
                    var path = Expand(Rot13(encoded));
                    var app = Resolve(path, used);
                    if (app is not null && !app.Application.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) result.Add(app);
                }
                catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException or COMException) { }
            }
        }
        return Select(result);
    }
    private static string Expand(string path)
    {
        if (path.Length > 38 && path[0] == '{' && path[38] == '\\' && Guid.TryParse(path[..38], out var id))
        {
            IntPtr memory = IntPtr.Zero;
            try { Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out memory)); path = Path.Combine(Marshal.PtrToStringUni(memory)!, path[39..]); }
            finally { if (memory != IntPtr.Zero) Marshal.FreeCoTaskMem(memory); }
        }
        return Environment.ExpandEnvironmentVariables(path);
    }
    internal static string ValidateTarget(string path, bool exists)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Any(char.IsControl)) throw new ArgumentException("近期软件入口不是本机有效路径。");
        path = Path.GetFullPath(path);
        if (path[3..].Contains(':') || Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".lnk")) throw new ArgumentException("近期软件仅支持本机程序或程序快捷方式。");
        Aurora.Recovery.RecoveryJournal.CheckLinks(path);
        if (exists && !File.Exists(path)) throw new FileNotFoundException("近期软件已移动或卸载。");
        return path;
    }
    internal static RecentApplication? Resolve(string target, DateTimeOffset used)
    {
        target = ValidateTarget(target, true);
        var executable = target;
        if (Path.GetExtension(target).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            object? shell = null, shortcut = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
                shortcut = ((dynamic)shell!).CreateShortcut(target);
                executable = ((dynamic)shortcut).TargetPath;
            }
            finally { if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut); if (shell is not null) Marshal.FinalReleaseComObject(shell); }
        }
        executable = ValidateTarget(executable, true);
        if (!Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var name = Path.GetFileNameWithoutExtension(target);
        if (name.Length == 0 || name.Length > 80 || name.Any(char.IsControl)) return null;
        return new(name, target, executable, used);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
}
