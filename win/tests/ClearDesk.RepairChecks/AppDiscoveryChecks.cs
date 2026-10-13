using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ClearDesk.Desktop;

internal static class AppDiscoveryChecks
{
    public static void Native(string root)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        string? path = null;
        string? error = null;
        try { path = AppCatalog.FindApp("cloudmusic"); }
        catch (InvalidOperationException failure) { error = failure.Message; }
        var result = new { found = path is not null, path, error, elapsed_ms = timer.ElapsedMilliseconds };
        var json = System.Text.Json.JsonSerializer.Serialize(result);
        File.WriteAllText(Path.Combine(root, "native-installation.json"), json);
        Console.WriteLine(json);
    }

    public static async Task RunAsync(string root, Func<string, Func<Task>, Task> check)
    {
        var fixture = Path.Combine(root, "custom-install");
        Directory.CreateDirectory(fixture);
        var executable = Path.Combine(fixture, "cloudmusic.exe");
        File.WriteAllText(executable, "Lookup fixture; never execute.");
        var registryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AuroraDiscoveryCheck-" + Guid.NewGuid().ToString("N");
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(registryPath);
            key.SetValue("DisplayName", "网易云音乐 Aurora discovery check");
            key.SetValue("InstallLocation", fixture);
            await check("CloudMusic is found at a custom registered installation", () =>
            {
                if (AppCatalog.FindApp("cloudmusic") != executable) throw new Exception("Custom installation was not discovered.");
                return Task.CompletedTask;
            });
            key.DeleteValue("InstallLocation");
            key.SetValue("DisplayIcon", '"' + executable + "\",0");
            await check("Quoted display icon with an icon index locates the executable", () =>
            {
                if (AppCatalog.FindApp("cloudmusic") != executable) throw new Exception("Display icon was not resolved.");
                return Task.CompletedTask;
            });
            key.DeleteValue("DisplayIcon");
            key.SetValue("UninstallString", '"' + Path.Combine(fixture, "uninstall.exe") + "\" /S");
            await check("Uninstaller directory supplies a candidate without executing it", () =>
            {
                if (AppCatalog.FindApp("cloudmusic") != executable) throw new Exception("Installation directory was not resolved.");
                return Task.CompletedTask;
            });
            key.DeleteValue("UninstallString");
            key.SetValue("DisplayIcon", Path.Combine(fixture, "other.exe"));
            File.WriteAllText(Path.Combine(fixture, "other.exe"), "Wrong identity; never execute.");
            await check("Unrelated executables cannot be selected as CloudMusic", () =>
            {
                try { if (AppCatalog.FindApp("cloudmusic").EndsWith("other.exe", StringComparison.OrdinalIgnoreCase)) throw new Exception("Wrong executable accepted."); }
                catch (InvalidOperationException) { }
                return Task.CompletedTask;
            });
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(registryPath, false); }

        var shortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AuroraDiscoveryCheck-" + Guid.NewGuid().ToString("N") + ".lnk");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(shortcutPath);
            ((dynamic)shortcut).TargetPath = executable;
            ((dynamic)shortcut).Save();
            await check("Start menu shortcut locates a custom installation", () =>
            {
                if (AppCatalog.FindApp("cloudmusic") != executable) throw new Exception("Shortcut target was not discovered.");
                return Task.CompletedTask;
            });
        }
        finally
        {
            if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
            File.Delete(shortcutPath);
        }
    }
}
