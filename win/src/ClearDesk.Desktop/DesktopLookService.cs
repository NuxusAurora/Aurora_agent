using System.IO;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal interface IDockSurface : IDisposable { void Apply(DockSettings settings); }
internal interface ILookStore { DesktopLookState Load(); void Save(DesktopLookState state); }
internal sealed record DesktopLookState(int Version, DockSettings Dock, DesktopTemplate[] Personal)
{
    public static DesktopLookState Initial => new(1, DockSettings.Initial, []);
    public DesktopLookState Copy() => this with { Dock = Dock.Copy(), Personal = Personal.Select(template => template.Copy()).ToArray() };
    public DesktopLookState Validate()
    {
        if (Version != 1 || Dock is null || Personal is null || Personal.Length > 20 || Personal.Any(template => template is null)) throw new ArgumentException("桌面外观配置不可用。");
        var templates = Personal.Select(template => template.Validate()).ToArray();
        var all = DesktopLooks.Templates.Concat(templates).ToArray();
        if (all.SelectMany(template => new[] { template.Id, template.Name }).Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length * 2)
            throw new ArgumentException("个人桌面模板名称或身份重复。");
        return new(Version, Dock.Validate(), templates);
    }
}

internal sealed class LookStore(string dataRoot) : ILookStore
{
    private readonly string _path = Path.Combine(dataRoot, "look.json");
    public DesktopLookState Load()
    {
        if (!File.Exists(_path)) return DesktopLookState.Initial;
        if (new FileInfo(_path).Length > 1_048_576) throw new InvalidDataException("桌面外观配置过大。");
        return (JsonSerializer.Deserialize<DesktopLookState>(File.ReadAllBytes(_path), JsonData.Options) ?? throw new InvalidDataException("桌面外观配置为空。")).Validate();
    }
    public void Save(DesktopLookState state)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state.Validate(), JsonData.Options);
        if (bytes.Length > 1_048_576) throw new InvalidDataException("个人模板代码总量超过1MiB，请减少模板或组件内容后保存。");
        Directory.CreateDirectory(dataRoot);
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, bytes); File.Move(temp, _path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed class DesktopLookService : IDisposable
{
    private readonly ILookStore _store;
    private readonly IDockSurface _surface;
    private readonly DesktopIconService _icons;
    private DesktopLookState _state;
    private readonly Func<string, bool> _knownDockItem;
    private readonly Func<object[]> _dockEntries;
    public DesktopLookState Snapshot => _state.Copy();
    public DesktopLookService(ILookStore store, IDockSurface surface, DesktopIconService icons, Func<string, bool>? knownDockItem = null, Func<object[]>? dockEntries = null)
    {
        _store = store; _surface = surface; _icons = icons;
        _knownDockItem = knownDockItem ?? (item => DockSettings.AllowedItems.Contains(item));
        _dockEntries = dockEntries ?? (() => []);
        _state = store.Load().Validate();
    }
    public void Start() { CheckDock(_state.Dock); _surface.Apply(_state.Dock.Copy()); }
    private void CheckDock(DockSettings dock)
    {
        if (dock.Items.Any(item => !_knownDockItem(item))) throw new ArgumentException("底栏包含未登记的入口，请从桌面重新拖入。");
    }
    public ActionPlan ExpandPlan(ActionPlan plan, DesktopState state, ScreenArea screen)
    {
        var actions = new List<DesktopAction>(); var projected = state.Copy();
        foreach (var action in plan.Actions)
        {
            if (action.Kind == "apply_template")
                foreach (var expanded in DesktopLooks.WidgetActions(Resolve(DesktopLooks.Templates.Concat(_state.Personal), action.Target!), projected, screen))
                { projected = Actions.Apply(projected, expanded, screen); actions.Add(expanded); }
            projected = Actions.Apply(projected, action, screen); actions.Add(action);
        }
        return plan with { Actions = [.. actions] };
    }
    public void ValidatePlan(ActionPlan plan)
    {
        var templates = DesktopLooks.Templates.Concat(_state.Personal).Select(template => template.Copy()).ToList();
        var dock = _state.Dock.Copy();
        foreach (var action in plan.Actions)
        {
            if (action.Kind == "configure_dock") dock = dock.Patch(action);
            if (action.Kind == "apply_template") dock = Resolve(templates, action.Target!).Dock.Copy();
            CheckDock(dock);
            if (action.Kind == "open_dock_item" && !_knownDockItem(action.Target!)) throw new ArgumentException("这个桌面入口没有登记，请从桌面重新拖入。");
            if (action.Kind == "save_template")
            {
                DesktopLooks.ValidateName(action.Target);
                if (DesktopLooks.Templates.Any(template => template.Name.Equals(action.Target, StringComparison.OrdinalIgnoreCase) || template.Id.Equals(action.Target, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("请给个人模板取一个新名字，内置模板会保留。");
                if (action.Target!.StartsWith("personal-", StringComparison.OrdinalIgnoreCase) || templates.Any(template => template.Id.Equals(action.Target, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("这个名字被模板身份保留，请换一个个人名称。");
                var existing = templates.FindIndex(template => template.Name.Equals(action.Target, StringComparison.OrdinalIgnoreCase));
                if (existing < 0 && templates.Count >= DesktopLooks.Templates.Length + 20) throw new ArgumentException("最多保存 20 套个人模板。");
                var predicted = new DesktopTemplate(existing < 0 ? "pending-" + templates.Count : templates[existing].Id, action.Target!, "个人保存的桌面组合。", ["个人"], dock.Copy(), "right", "normal", []);
                if (existing >= 0) templates[existing] = predicted; else templates.Add(predicted);
            }
        }
    }
    public string Configure(DesktopAction action, CancellationToken cancellation)
    {
        Commit(_state with { Dock = _state.Dock.Patch(action) }, cancellation);
        return _state.Dock.Enabled ? "已调整桌面底栏。" : "已收起桌面底栏。";
    }
    public async Task<string> ApplyTemplateAsync(string target, CancellationToken cancellation)
    {
        var template = Resolve(DesktopLooks.Templates.Concat(_state.Personal), target).Copy();
        var before = _state.Copy();
        Commit(_state with { Dock = template.Dock.Copy() }, cancellation);
        try { await _icons.ArrangeAsync(template.IconSide, template.IconDensity, cancellation); }
        catch (Exception error)
        {
            try { Commit(before, CancellationToken.None); }
            catch (Exception rollback) { throw new InvalidOperationException("模板未完成，底栏恢复也失败，请重新启动Aurora。", new AggregateException(error, rollback)); }
            throw;
        }
        return "已应用“" + template.Name + "”模板：组件布局、底栏和图标排列已调整。";
    }
    public string SaveTemplate(string name, DesktopState widgets, ScreenArea screen, CancellationToken cancellation)
    {
        ValidatePlan(new("", [new("save_template", Target: name)]));
        var existing = _state.Personal.FirstOrDefault(template => template.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var id = existing?.Id;
        for (var n = 1; id is null; n++) if (_state.Personal.All(template => template.Id != "personal-" + n)) id = "personal-" + n;
        var (side, density) = _icons.ReadConfiguration();
        var saved = new DesktopTemplate(id!, name, "个人保存的组件、底栏与图标排列组合。", ["个人"], _state.Dock.Copy(), side, density, [], DesktopLooks.CaptureWidgets(widgets, screen));
        var personal = _state.Personal.Where(template => template.Id != id).Append(saved).ToArray();
        cancellation.ThrowIfCancellationRequested();
        var next = (_state with { Personal = personal }).Validate();
        _store.Save(next.Copy()); _state = next.Copy();
        return "已保存“" + name + "”。以后说“使用" + name + "模板”即可调用。";
    }
    public string DescribeConfiguration() => JsonSerializer.Serialize(new
    {
        dock = _state.Dock,
        desktop_entries = _dockEntries(),
        templates = DesktopLooks.Templates.Concat(_state.Personal).Select(template => new { template.Id, template.Name, template.Description, template.Tags })
    }, JsonData.Options);
    private static DesktopTemplate Resolve(IEnumerable<DesktopTemplate> templates, string target) => templates.FirstOrDefault(template => template.Id.Equals(target, StringComparison.OrdinalIgnoreCase) || template.Name.Equals(target, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("没有找到这套桌面模板，请使用模板列表中的名字。");
    private void Commit(DesktopLookState next, CancellationToken cancellation)
    {
        next = next.Validate(); CheckDock(next.Dock); cancellation.ThrowIfCancellationRequested();
        var before = _state.Copy();
        try
        {
            _surface.Apply(next.Dock.Copy());
            cancellation.ThrowIfCancellationRequested();
            _store.Save(next.Copy()); _state = next.Copy();
        }
        catch (Exception error)
        {
            try { _surface.Apply(before.Dock.Copy()); }
            catch (Exception rollback) { throw new InvalidOperationException("底栏调整失败且未完全恢复，请重新打开Aurora。", new AggregateException(error, rollback)); }
            throw;
        }
    }
    public void Dispose() => _surface.Dispose();
}
