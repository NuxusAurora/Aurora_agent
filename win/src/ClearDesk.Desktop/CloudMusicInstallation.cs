using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ClearDesk.Desktop;

// Installation evidence stays in the Windows adapter. It is never a command to execute.
internal static class CloudMusicInstallation
{
    public static string? Find()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var appPath = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\cloudmusic.exe");
                if (ExistingExecutable(appPath?.GetValue(null) as string) is { } registered) return registered;
                using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var installed = uninstall.OpenSubKey(name);
                    var label = installed?.GetValue("DisplayName") as string ?? name;
                    if (!label.Contains("网易云", StringComparison.OrdinalIgnoreCase) &&
                        !label.Contains("CloudMusic", StringComparison.OrdinalIgnoreCase) &&
                        !label.Contains("NetEase Cloud Music", StringComparison.OrdinalIgnoreCase)) continue;
                    if (installed?.GetValue("InstallLocation") is string location &&
                        ExistingExecutable(Path.Combine(Environment.ExpandEnvironmentVariables(location.Trim().Trim('"')), "cloudmusic.exe")) is { } fromFolder) return fromFolder;
                    if (ExistingExecutable(installed?.GetValue("DisplayIcon") as string) is { } fromIcon) return fromIcon;
                    var uninstaller = ExecutablePath(installed?.GetValue("UninstallString") as string);
                    if (uninstaller is not null && Path.GetDirectoryName(uninstaller) is { } directory &&
                        ExistingExecutable(Path.Combine(directory, "cloudmusic.exe")) is { } fromUninstaller) return fromUninstaller;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
            { /* Inaccessible or stale installation evidence does not prevent other sources. */ }
        }
        return FindShortcut();
    }

    private static string? FindShortcut()
    {
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return null;
            shell = Activator.CreateInstance(type);
            if (shell is null) return null;
            var folders = new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms,
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory };
            foreach (var folder in folders.Select(Environment.GetFolderPath).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.lnk", new EnumerationOptions
                { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                {
                    object? shortcut = null;
                    try
                    {
                        shortcut = ((dynamic)shell).CreateShortcut(file);
                        if (ExistingExecutable((string)((dynamic)shortcut).TargetPath) is { } target) return target;
                    }
                    catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException) { }
                    finally { if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); }
                }
            }
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException) { }
        finally { if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); }
        return null;
    }

    private static string? ExistingExecutable(string? evidence)
    {
        var path = ExecutablePath(evidence);
        return path is not null && Path.GetFileName(path).Equals("cloudmusic.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
    }

    private static string? ExecutablePath(string? evidence)
    {
        if (string.IsNullOrWhiteSpace(evidence)) return null;
        var value = Environment.ExpandEnvironmentVariables(evidence.Trim());
        string path;
        if (value.StartsWith('"'))
        {
            var end = value.IndexOf('"', 1);
            if (end < 0) return null;
            path = value[1..end];
        }
        else
        {
            var match = Regex.Match(value, @"^(.+?\.exe)(?:\s|,|$)", RegexOptions.IgnoreCase);
            if (!match.Success) return null;
            path = match.Groups[1].Value;
        }
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        try { return Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }
}
