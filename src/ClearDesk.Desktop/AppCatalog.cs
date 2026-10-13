using System.IO;
using Microsoft.Win32;
using ClearDesk.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace ClearDesk.Desktop;

internal static class AppCatalog
{
    private sealed record Installation(string Path, string? AppId);
    public static void Start(string app)
    {
        var installed = Find(app);
        if (installed.AppId is null) { using var process = Process.Start(new ProcessStartInfo(installed.Path) { UseShellExecute = true }); return; }
        var manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45ba127d-10a8-46ea-8ab7-56ea9078943c"))!)!;
        try { Marshal.ThrowExceptionForHR(((IActivationManager)manager).ActivateApplication(installed.AppId, "", 2, out _)); }
        finally { Marshal.FinalReleaseComObject(manager); }
    }
    public static string AppName(string app) => app switch { "cloudmusic" => "网易云音乐", "vscode" => "VS Code", "word" => "Word", "codex" => "Codex", _ => app };
    public static string FindApp(string app) => Find(app).Path;
    private static Installation Find(string app)
    {
        var exe = app switch { "cloudmusic" => "cloudmusic.exe", "vscode" => "Code.exe", "word" => "WINWORD.EXE", "codex" => "Codex.exe", _ => throw new ArgumentException("未知软件。") };
        if (app != "codex")
        {
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe);
                if (key?.GetValue(null) is string registered && File.Exists(registered.Trim('"'))) return new(registered.Trim('"'), null);
            }
        }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var program = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var program86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var candidates = app switch
        {
            "cloudmusic" => new[] { Path.Combine(program, "NetEase", "CloudMusic", exe), Path.Combine(program86, "NetEase", "CloudMusic", exe), Path.Combine(local, "NetEase", "CloudMusic", exe) },
            "vscode" => new[] { Path.Combine(local, "Programs", "Microsoft VS Code", exe), Path.Combine(program, "Microsoft VS Code", exe) },
            "word" => new[] { Path.Combine(program, "Microsoft Office", "root", "Office16", exe), Path.Combine(program86, "Microsoft Office", "root", "Office16", exe) },
            "codex" => new[] { Path.Combine(local, "Programs", "OpenAI", "Codex", exe) },
            _ => Array.Empty<string>()
        };
        if (candidates.FirstOrDefault(File.Exists) is { } found) return new(found, null);
        if (app == "cloudmusic" && CloudMusicInstallation.Find() is { } discovered) return new(discovered, null);
        if (app == "codex")
        {
            foreach (var package in new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", "OpenAI.Codex_2p2nqsd0c76g0"))
            {
                var root = Path.GetFullPath(package.InstalledLocation.Path);
                var manifest = XDocument.Load(Path.Combine(root, "AppxManifest.xml"));
                foreach (var application in manifest.Descendants().Where(element => element.Name.LocalName == "Application"))
                {
                    var relative = (string?)application.Attribute("Executable"); var id = (string?)application.Attribute("Id");
                    if (relative is null || id != "App" || !Path.GetFileName(relative).Equals("ChatGPT.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var path = Path.GetFullPath(Path.Combine(root, relative));
                    if (path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(path)) return new(path, package.Id.FamilyName + "!" + id);
                }
            }
        }
        throw new InvalidOperationException(app == "cloudmusic"
            ? "没有找到已安装的网易云音乐；已检查安装注册信息、常用位置、开始菜单和桌面快捷方式。请先安装，或为已有软件创建快捷方式后重试。"
            : $"没有在已接入的安装位置找到 {AppName(app)}；后续可增加自定义软件路径。");
    }
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivationManager
    { [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId, [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint processId); }
}
