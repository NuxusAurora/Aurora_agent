using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal enum DockIntentKind { Open, Pin, Move, Remove, ReportError }
internal sealed record DockIntent(DockIntentKind Kind, string? Item = null, string[]? Targets = null, int Index = -1, string? Message = null);

internal sealed class DockInteractions(DesktopLookService looks, DockEntries entries, IDockLauncher launcher, Func<bool> busy, Action<string> error)
{
    internal bool Handle(DockIntent intent)
    {
        try
        {
            if (intent.Kind == DockIntentKind.ReportError) { error(intent.Message ?? "拖入失败，请重试。"); return false; }
            if (intent.Kind == DockIntentKind.Open)
            {
                if (intent.Item is null || !entries.Contains(intent.Item)) throw new ArgumentException("这个底栏入口没有登记，请从桌面重新拖入。");
                launcher.Open(intent.Item); return true;
            }
            if (busy()) throw new InvalidOperationException("桌面正在调整，请稍后再拖动。");
            var settings = looks.Snapshot.Dock;
            var items = settings.Items.ToList();
            if (intent.Kind == DockIntentKind.Pin)
            {
                var before = entries.Snapshot;
                try
                {
                    var pinned = entries.Register(intent.Targets ?? []);
                    var index = intent.Index < 0 ? items.Count : Math.Clamp(intent.Index, 0, items.Count);
                    foreach (var item in pinned) { items.Remove(item); items.Insert(Math.Min(index++, items.Count), item); }
                    looks.Configure(new("configure_dock", Enabled: true, Items: [.. items]), CancellationToken.None);
                }
                catch { if (!entries.Snapshot.SequenceEqual(before)) entries.Restore(before); throw; }
            }
            else
            {
                if (intent.Kind is not (DockIntentKind.Move or DockIntentKind.Remove)) throw new ArgumentException("底栏操作不可用。");
                var old = items.IndexOf(intent.Item!);
                if (old < 0) throw new ArgumentException("底栏入口已变化，请重新拖动。");
                items.RemoveAt(old);
                if (intent.Kind == DockIntentKind.Move) items.Insert(Math.Clamp(intent.Index < 0 ? items.Count : intent.Index - (old < intent.Index ? 1 : 0), 0, items.Count), intent.Item!);
                looks.Configure(new("configure_dock", Enabled: items.Count != 0, Items: [.. items]), CancellationToken.None);
            }
            return true;
        }
        catch (Exception failure) { error(failure.Message); return false; }
    }
}
