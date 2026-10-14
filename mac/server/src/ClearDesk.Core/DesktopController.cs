namespace ClearDesk.Core;

public sealed class DesktopController
{
    private readonly IStateStore _store;
    private readonly IWidgetHost _host;
    private readonly IExternalActions _external;
    private readonly ScreenArea _screen;
    private readonly Func<ScreenArea[]> _reserved;
    private readonly Func<WidgetLayoutMap?> _layoutMap;
    private readonly Stack<DesktopState> _history = new();
    private DesktopState _state;
    public DesktopState Snapshot => _state.Copy();
    public bool CanUndo => _history.Count > 0;

    public DesktopController(DesktopState initial, ScreenArea screen, IStateStore store, IWidgetHost host, IExternalActions external, Func<ScreenArea[]>? reservedAreas = null, Func<WidgetLayoutMap?>? layoutMap = null)
    {
        _screen = screen; _store = store; _host = host; _external = external; _reserved = reservedAreas ?? (() => []);
        _layoutMap = layoutMap ?? (() => null);
        _state = Actions.ValidateStored(initial, screen); _host.Apply(_state.Copy());
    }

    public async Task<ExecutionReport> ExecuteAsync(ActionPlan plan, int expectedRevision, CancellationToken cancellation = default, string? userRequest = null, Action<string>? progress = null)
    {
        if (expectedRevision != _state.Revision) throw new InvalidOperationException("桌面刚刚发生了变化，请重新发送这句话。");
        if (plan.Actions is null || plan.Actions.Length > 12) throw new ArgumentException("一次最多提交 12 个操作。");
        plan = _external.ExpandPlan(plan, _state.Copy(), _screen);
        var reserved = _reserved();
        var map = plan.Actions.Any(action => Actions.CreationKinds.Contains(action.Kind)) ? _layoutMap() : null;
        Actions.ValidateAndProject(_state, plan, _screen, reserved, map);
        _external.ValidatePlan(plan);
        foreach (var import in plan.Actions.Where(x => x.Kind == "import_lrc"))
            if (userRequest is null || !userRequest.Contains(import.LrcPath!, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("只能导入你在这句话里明确提供的 LRC 路径。");
        var before = _state.Copy();
        var results = new List<ActionResult>();
        var remembered = false;
        foreach (var action in plan.Actions)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Invoke(action.Kind);
            cancellation.ThrowIfCancellationRequested();
            try
            {
                if (action.Kind == "undo")
                {
                    if (!CanUndo) results.Add(new("undo", false, "还没有可以撤销的组件调整。"));
                    else { Undo(); results.Add(new("undo", true, "已恢复上一组组件调整。")); }
                }
                else if (Actions.IsExternal(action))
                {
                    var message = await _external.ExecuteAsync(action, _state.Copy(), _screen, cancellation);
                    results.Add(new(action.Kind, true, message));
                }
                else
                {
                    var next = Actions.Apply(_state, action, _screen, reserved, map);
                    Commit(next);
                    if (!remembered) { _history.Push(before); remembered = true; }
                    results.Add(new(action.Kind, true, Describe(action, next)));
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                results.Add(new(action.Kind, false, error.Message));
                // Later actions may reference an instance that failed to be created.
                // Stop, report partial completion, and keep successful operations undoable.
                break;
            }
        }
        return new([.. results]);
    }

    public void Undo()
    {
        if (_history.Count == 0) return;
        var next = _history.Peek() with { Revision = checked(_state.Revision + 1) };
        Commit(next); _history.Pop();
    }

    private void Commit(DesktopState next)
    {
        _store.Save(next.Copy());
        try { _host.Apply(next.Copy()); }
        catch
        {
            try { _store.Save(_state.Copy()); }
            finally { _host.Apply(_state.Copy()); }
            throw;
        }
        _state = next.Copy();
    }

    private static string Describe(DesktopAction action, DesktopState state) => action.Kind switch
    {
        "set_lyrics_count" => $"歌词已设为 {state.Widgets.Count(x => x.Kind == "lyrics")} 份。",
        "set_cat_count" => $"桌面现在有 {state.Widgets.Count(x => x.Kind == "cat")} 只小猫。",
        "set_clock_count" => state.Widgets.Any(widget => widget.Kind == "clock") ? "已显示桌面时钟。" : "已收起桌面时钟。",
        "move_widget" => $"已移动{TargetName(action.Target)}。",
        "set_font" => $"已把{TargetName(action.Target)}的字号设为 {action.FontSize:0}。",
        "set_color" => $"已调整{TargetName(action.Target)}的颜色。",
        "set_appearance" => "已调整组件的浅深外观。",
        "remove_widget" => "已移除所选组件。",
        "create_widget" => "已创建并排列自编组件：" + state.Widgets.Last(widget => widget.Kind == "custom").Document!.Title + "。",
        "update_widget" => "已更新自编组件并重新排列。",
        "arrange_widgets" => "已排列组件，避开聊天入口和底栏。",
        _ => "操作已完成。"
    };
    private static string TargetName(string? target) => target switch
    {
        "all_lyrics" => "所有歌词", "all_cats" => "所有小猫", "all_widgets" => "桌面组件", "last_created" => "新加的组件",
        _ when target?.StartsWith("lyrics-", StringComparison.Ordinal) == true => "第 " + target.Split('-')[1] + " 份歌词",
        _ when target?.StartsWith("cat-", StringComparison.Ordinal) == true => "第 " + target.Split('-')[1] + " 只小猫",
        _ => "所选组件"
    };
}
