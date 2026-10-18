using System.IO;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Composition and selection. A selection never cancels or replaces a running session.
internal sealed class ProjectConversationHub : IDisposable
{
    private readonly Dictionary<string, ConversationSession> _sessions = [];
    private readonly Func<ConversationSession, GatewaySettings?, ConversationServices> _create;
    private readonly DesktopController _controller;
    private readonly ScreenArea _screen;
    private readonly DesktopOperationCoordinator _commits;
    private GatewaySettings? _settings;
    private bool _disposed;
    internal ProjectConversationStore Store { get; }
    // The editable placeholder is created on demand, never kept after explicit exit.
    internal ConversationSession Active => Get(Store.SelectedChat ?? Store.AddChat(Store.Projects[0].Id).Id);
    internal bool AnyBusy => _sessions.Values.Any(session => session.IsBusy);
    internal bool IsRunning(string id) => _sessions.TryGetValue(id, out var session) && session.IsBusy;
    internal event Action<ConversationSession?, SessionChange>? Changed;

    internal ProjectConversationHub(string dataRoot, string defaultDirectory, DesktopController controller, ScreenArea screen,
        GatewaySettings? settings, Func<ConversationSession, GatewaySettings?, ConversationServices> create, DesktopOperationCoordinator? commits = null)
    {
        Store = new(dataRoot); _controller = controller; _screen = screen; _settings = settings; _create = create; _commits = commits ?? new(controller);
        if (Store.Projects.Count == 0)
        {
            if (Store.Warning.Length != 0) throw new IOException(Store.Warning + "未自动创建或覆盖项目。");
            Store.AddProject(defaultDirectory);
        }
        if (Store.Chats.Count == 0)
        {
            var first = Store.AddChat(Store.Projects[0].Id);
            var destination = Store.SessionDirectory(first.Id);
            Directory.CreateDirectory(destination);
            // Keep legacy originals untouched. New conversations never share these files.
            foreach (var relative in new[] { "chat-history.json", Path.Combine("gateway-context", "planner-context.json") })
            {
                var source = Path.Combine(dataRoot, relative); var target = Path.Combine(destination, relative);
                if (!File.Exists(source) || File.Exists(target)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(source, target, false);
            }
        }
        if (Store.SelectedChat is null) Store.Select(Store.Chats[0].Id);
    }
    internal ConversationSession Get(string id)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ProjectConversationHub));
        if (_sessions.TryGetValue(id, out var existing)) return existing;
        var definition = Store.Chats.Single(chat => chat.Id == id);
        var project = Store.Projects.Single(project => project.Id == definition.ProjectId);
        var session = new ConversationSession(definition, project, Store.SessionDirectory(id), _screen, () => _controller.Snapshot, ExecuteAsync);
        try { session.Bind(_create(session, _settings)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        { session.Bind(new(new UnavailableGatewayPlanner("项目暂不可用：" + error.Message))); }
        session.Changed += OnChanged; _sessions.Add(id, session); return session;
    }
    private void OnChanged(ConversationSession session, SessionChange change)
    { if (!_disposed) Changed?.Invoke(session, change); }
    private async Task<ExecutionReport> ExecuteAsync(ActionPlan plan, int revision, CancellationToken cancellation, string request, Action<string> progress)
    {
        return await _commits.ExecuteAsync(plan, revision, cancellation, request, progress);
    }
    internal void Select(string id)
    {
        var candidate = Get(id); var previous = Active; previous.SaveDraft();
        var discard = previous.Definition.Id != id && previous.CanDiscard ? previous.Definition.Id : null;
        Store.Select(id, discard); ReleaseDiscarded(discard);
        Changed?.Invoke(candidate, SessionChange.History | SessionChange.Status | SessionChange.Draft);
    }
    internal ConversationSession NewChat(string projectId)
    {
        var previous = Store.SelectedChat is null ? null : Active; previous?.SaveDraft();
        var discard = previous?.CanDiscard == true ? previous.Definition.Id : null;
        var definition = Store.AddChat(projectId, discard); ReleaseDiscarded(discard); var session = Get(definition.Id);
        Changed?.Invoke(session, SessionChange.History | SessionChange.Status | SessionChange.Draft); return session;
    }
    internal void AddProject(string directory)
    {
        var project = Store.AddProject(directory); NewChat(project.Id);
    }
    internal ProjectFolder AddBackgroundProject(string directory)
    {
        var project = Store.AddProject(directory); Changed?.Invoke(null, SessionChange.Status); return project;
    }
    internal ConversationSession NewBackgroundChat(string projectId)
    {
        var session = Get(Store.AddChat(projectId, select: false).Id);
        Changed?.Invoke(session, SessionChange.Status); return session;
    }
    internal void RenameChat(string id, string title)
    {
        Store.RenameChat(id, title);
        if (_sessions.TryGetValue(id, out var session)) session.Rename(Store.Chats.Single(chat => chat.Id == id));
        Changed?.Invoke(session, SessionChange.Status);
    }
    internal void DiscardEmpty()
    {
        var ids = _sessions.Values.Where(session => session.CanDiscard).Select(session => session.Definition.Id).ToHashSet();
        Store.DiscardEmpty(ids);
        foreach (var id in ids) ReleaseDiscarded(id);
    }
    private void ReleaseDiscarded(string? id)
    {
        if (id is not null && _sessions.Remove(id, out var session)) { session.Changed -= OnChanged; session.Dispose(); }
        // Only unregister the empty draft. Never delete project files or original metadata.
    }
    internal Task<(ActionPlan? Plan, ExecutionReport? Report)> RunActiveAsync(string text, string userName)
    {
        var session = Active;
        Store.RenameFromRequest(session.Definition.Id, text);
        session.Rename(Store.Chats.Single(chat => chat.Id == session.Definition.Id));
        return session.RunAsync(text, userName);
    }
    internal ConnectionChange PrepareConnection(GatewaySettings? settings)
    {
        if (AnyBusy) throw new InvalidOperationException("请等所有对话停止后再更换账号。");
        var staged = new List<(ConversationSession Session, ConversationServices Services)>();
        try
        {
            foreach (var session in _sessions.Values) staged.Add((session, _create(session, settings)));
            return new(this, settings, staged);
        }
        catch { foreach (var entry in staged) entry.Services.Dispose(); throw; }
    }
    internal sealed class ConnectionChange(ProjectConversationHub owner, GatewaySettings? settings,
        List<(ConversationSession Session, ConversationServices Services)> staged) : IDisposable
    {
        private bool _published;
        internal void Publish()
        {
            if (owner.AnyBusy) throw new InvalidOperationException("对话状态已变化，请重试。");
            foreach (var entry in staged) entry.Session.Bind(entry.Services);
            owner._settings = settings; _published = true;
            owner.Changed?.Invoke(owner.Active, SessionChange.History | SessionChange.Status | SessionChange.Draft);
        }
        public void Dispose() { if (!_published) foreach (var entry in staged) entry.Services.Dispose(); }
    }
    internal async Task StopAsync()
    {
        foreach (var session in _sessions.Values) session.Cancel();
        await Task.WhenAll(_sessions.Values.Select(session => session.RunningTask ?? Task.FromResult<(ActionPlan?, ExecutionReport?)>((null, null))));
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; Changed = null;
        foreach (var session in _sessions.Values) { session.Changed -= OnChanged; session.Dispose(); }
    }
}
