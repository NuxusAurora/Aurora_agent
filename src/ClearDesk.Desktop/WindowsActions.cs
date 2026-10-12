using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed class WindowsActions(MusicSource music, DesktopIconService icons) : IExternalActions
{
    public async Task<string> ExecuteAsync(DesktopAction action, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (action.Kind == "arrange_icons") return await icons.ArrangeAsync(action.Target!, action.Anchor, cancellation);
        if (action.Kind == "restore_icons") return await icons.RestoreAsync(cancellation);
        if (action.Kind == "import_lrc") { music.Import(action.LrcPath!); return "已导入歌词。"; }
        if (action.Kind == "quit")
        {
            _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() => System.Windows.Application.Current.Shutdown(), System.Windows.Threading.DispatcherPriority.ContextIdle);
            return "已退出清桌。";
        }
        if (action.Kind == "media_control") return await music.ControlAsync(action.Target!, cancellation);
        if (action.Kind == "open_website")
        {
            var uri = Actions.ValidateUrl(action.Url);
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return "已向默认浏览器发送打开请求：" + uri.Host + "。";
        }
        if (action.Kind != "open_app" || action.App is null || !Actions.Apps.Contains(action.App)) throw new ArgumentException("软件操作不受支持。");
        var path = FindApp(action.App);
        using var application = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        return $"已启动 {AppName(action.App)}。";
    }
    public static string AppName(string app) => app switch { "cloudmusic" => "网易云音乐", "vscode" => "VS Code", "word" => "Word", "codex" => "Codex", _ => app };
    public static string FindApp(string app)
    {
        var exe = app switch { "cloudmusic" => "cloudmusic.exe", "vscode" => "Code.exe", "word" => "WINWORD.EXE", "codex" => "Codex.exe", _ => throw new ArgumentException("未知软件。") };
        if (app != "codex")
        {
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe);
                if (key?.GetValue(null) is string registered && File.Exists(registered.Trim('"'))) return registered.Trim('"');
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
        return candidates.FirstOrDefault(File.Exists) ?? throw new InvalidOperationException($"没有在已接入的安装位置找到 {AppName(app)}；后续可增加自定义软件路径。");
    }
}
