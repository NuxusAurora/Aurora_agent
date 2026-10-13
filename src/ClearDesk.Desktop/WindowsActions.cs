using System.Diagnostics;
using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed class WindowsActions(MusicSource music, DesktopIconService icons, DesktopLookService looks, IDockLauncher launcher) : IExternalActions
{
    public void ValidatePlan(ActionPlan plan) => looks.ValidatePlan(plan);
    public ActionPlan ExpandPlan(ActionPlan plan, DesktopState state, ScreenArea screen) => looks.ExpandPlan(plan, state, screen);
    public async Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (action.Kind == "configure_dock") return looks.Configure(action, cancellation);
        if (action.Kind == "apply_template") return await looks.ApplyTemplateAsync(action.Target!, cancellation);
        if (action.Kind == "save_template") return looks.SaveTemplate(action.Target!, state, screen, cancellation);
        if (action.Kind == "open_dock_item") return launcher.Open(action.Target!);
        if (action.Kind == "arrange_icons") return await icons.ArrangeAsync(action.Target!, action.Anchor, cancellation);
        if (action.Kind == "restore_icons") return await icons.RestoreAsync(cancellation);
        if (action.Kind == "set_icons_visible") return await icons.SetVisibleAsync(action.Enabled!.Value, cancellation);
        if (action.Kind == "import_lrc") { music.Import(action.LrcPath!); return "已导入歌词。"; }
        if (action.Kind == "quit")
        {
            _ = System.Windows.Application.Current.Dispatcher.InvokeAsync(() => System.Windows.Application.Current.Shutdown(), System.Windows.Threading.DispatcherPriority.ContextIdle);
            return "已退出Aurora。";
        }
        if (action.Kind == "media_control") return await music.ControlAsync(action.Target!, cancellation);
        if (action.Kind == "open_website")
        {
            var uri = Actions.ValidateUrl(action.Url);
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return "已向默认浏览器发送打开请求：" + uri.Host + "。";
        }
        if (action.Kind != "open_app" || action.App is null || !Actions.Apps.Contains(action.App)) throw new ArgumentException("软件操作不受支持。");
        AppCatalog.Start(action.App);
        return $"已启动 {AppCatalog.AppName(action.App)}。";
    }
}
