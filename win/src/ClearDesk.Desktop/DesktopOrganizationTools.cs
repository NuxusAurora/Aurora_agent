using System.Text.Json;
using System.Windows.Threading;
using Aurora.Tools;
using Aurora.Recovery;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed class DesktopOrganizationTools(DockEntries entries, DesktopLookService looks, Dispatcher dispatcher,
    RecoveryJournal? recovery = null, Func<CancellationToken, RecentApplication[]>? read = null) : IDesktopOrganizationAdapter
{
    private RecentApplication[] _candidates = [];
    public void Reset() => _candidates = [];
    public string Describe(string tool, JsonElement arguments) => tool == "pin_recent_apps"
        ? "固定最近使用的软件，替换当前底栏名单：\n" + string.Join("\n", Candidates(arguments).Select(app => app.Name + " → " + app.Target)) + "\n\n"
        : tool == "read_recent_apps" ? "读取当前Windows账号的软件最近启动记录，仅向模型提供名称和时间。\n\n"
        : "Windows任务栏自动隐藏设置及读回。\n\n";
    private RecentApplication[] Candidates(JsonElement arguments)
    {
        if (_candidates.Length == 0) throw new InvalidOperationException("没有本次已读取的近期软件，底栏保持原状。");
        return _candidates.Take(arguments.GetProperty("count").GetInt32()).ToArray();
    }
    public async Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (tool == "read_recent_apps")
        {
            _candidates = await Task.Run(() => (read ?? RecentApplications.Read)(cancellation), cancellation);
            var dock = await dispatcher.InvokeAsync(() => new { enabled = looks.Snapshot.Dock.Enabled, ids = looks.Snapshot.Dock.Items, entries = entries.Describe() });
            return JsonSerializer.Serialize(new { source = "Windows UserAssist v5 launch records", count = _candidates.Length, partial = _candidates.Length < 8,
                apps = _candidates.Select(app => new { id = DockEntries.RecentIdentity(app.Target), name = app.Name, last_used = app.LastUsed }),
                current_dock = dock,
                scope = "本机已记录且仍可启动的传统桌面软件；记录关闭、未知版本和无法解析的商店应用不会补造" }, JsonData.Options);
        }
        if (tool == "pin_recent_apps")
        {
            var apps = Candidates(arguments);
            return await dispatcher.InvokeAsync(() =>
            {
                cancellation.ThrowIfCancellationRequested(); var before = entries.Snapshot;
                var oldDock = looks.Snapshot.Dock;
                try
                {
                    var ids = entries.RegisterRecent(apps);
                    looks.Configure(new("configure_dock", Enabled: true, Anchor: arguments.GetProperty("appearance").GetString(), Items: ids), cancellation);
                    if (!looks.Snapshot.Dock.Enabled || !looks.Snapshot.Dock.Items.SequenceEqual(ids)) throw new InvalidOperationException("底栏读回未匹配。");
                    return JsonSerializer.Serialize(new { verified = true, count = ids.Length, requested = arguments.GetProperty("count").GetInt32(), names = apps.Select(app => app.Name), partial = ids.Length < arguments.GetProperty("count").GetInt32() }, JsonData.Options);
                }
                catch (Exception error)
                {
                    try
                    {
                        looks.Configure(new("configure_dock", Enabled: oldDock.Enabled, Anchor: oldDock.Style, FontSize: oldDock.IconSize, Items: oldDock.Items), CancellationToken.None);
                        entries.Restore(before);
                    }
                    catch (Exception rollback) { throw new InvalidOperationException("近期软件固定失败，底栏恢复也失败。", new AggregateException(error, rollback)); }
                    throw;
                }
            });
        }
        if (tool == "set_taskbar_autohide") await TaskbarSettings.SetAsync(arguments.GetProperty("enabled").GetBoolean(), cancellation, recovery);
        else if (tool != "read_taskbar_state") throw new ArgumentException("未知桌面整理工具。");
        return JsonSerializer.Serialize(new { verified = true, autohide = (TaskbarSettings.ReadState() & 1) != 0 }, JsonData.Options);
    }
}
