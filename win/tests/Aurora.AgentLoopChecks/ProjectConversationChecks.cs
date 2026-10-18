using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class ProjectConversationChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var data = Path.Combine(root, "project-chats");
        var store = new ProjectConversationStore(data);
        var a = store.AddProject(Path.Combine(root, "alpha"));
        var b = store.AddProject(Path.Combine(root, "beta"));
        check(a.Name == "alpha" && b.Name == "beta", "project labels use actual directory names rather than display aliases");
        var a1 = store.AddChat(a.Id); var a2 = store.AddChat(a.Id); var b1 = store.AddChat(b.Id); var b2 = store.AddChat(b.Id);
        check(store.Projects.Count == 2 && store.Chats.Count == 4 && Directory.Exists(a.Directory) && Directory.Exists(b.Directory),
            "multiple real project folders each own multiple distinct conversations");
        store.Select(a1.Id); store.RenameFromRequest(a1.Id, "第一条真实需求");
        var restored = new ProjectConversationStore(data);
        check(restored.SelectedChat == a1.Id && restored.Chats.Single(chat => chat.Id == a1.Id).Title == "第一条真实需求" &&
            restored.SessionDirectory(a1.Id) != restored.SessionDirectory(a2.Id), "project/chat identities, selection and names survive reload in separate storage");
        try { store.AddProject(Path.GetPathRoot(root)!); throw new Exception("Root accepted"); }
        catch (ArgumentException) { check(true, "project selection rejects a whole disk root"); }
        var failedPath = Path.Combine(root, "project-store-not-directory"); File.WriteAllText(failedPath, "fixture");
        var failed = new ProjectConversationStore(failedPath);
        try { failed.AddProject(Path.Combine(root, "unsaved-project")); throw new Exception("Save accepted"); }
        catch (IOException) { check(failed.Projects.Count == 0, "failed project persistence does not publish a fake in-memory entry"); }

        using var first = Session(a1, a, store.SessionDirectory(a1.Id));
        using var second = Session(b1, b, store.SessionDirectory(b1.Id));
        var p1 = new WaitingPlanner(() => first.Thinking.Effort); var p2 = new WaitingPlanner(() => second.Thinking.Effort);
        first.Bind(new(p1)); second.Bind(new(p2));
        check(first.CanDiscard, "an untouched idle conversation is eligible for unregistering");
        first.Thinking.Select(1); second.Thinking.Select(4);
        check(first.Thinking.Effort == "low" && second.Thinking.Effort == "max"
            && new ThinkingPreferences(data).Gear == 3, "each conversation owns its effort without modifying another conversation or the Light default");
        check(!first.CanDiscard, "a conversation with a customized thinking gear is retained when switching away");
        first.Draft = "Alpha draft"; first.SaveDraft(); second.Draft = "Beta draft"; second.SaveDraft();
        check(!first.CanDiscard && !second.CanDiscard, "unsent drafts are retained instead of silently discarded");
        var attachment = Path.Combine(a.Directory, "sample.txt"); File.WriteAllText(attachment, "attachment fixture");
        first.AddAttachment(attachment);
        first.Draft = ""; check(!first.CanDiscard, "a conversation holding an attachment is not empty");
        check(first.Attachments.Count == 1 && second.Attachments.Count == 0 && first.DescribeContext().Contains(a.Directory.Replace("\\", "\\\\")),
            "attachments and actual working-directory context stay inside the owning conversation");
        var run1 = first.RunAsync("第一条运行", "用户"); var run2 = second.RunAsync("第二条运行", "用户");
        await Task.WhenAll(p1.Started.Task, p2.Started.Task).WaitAsync(TimeSpan.FromSeconds(3));
        check(p1.RequestedEffort == "low" && p2.RequestedEffort == "max", "concurrent planners read their owning conversation's effort");
        first.Thinking.Select(2);
        check(second.Thinking.Gear == 4 && second.Thinking.Effort == "max", "editing the selected conversation cannot change the background conversation's strength");
        var later = Path.Combine(a.Directory, "next-turn.txt"); File.WriteAllText(later, "next turn"); first.AddAttachment(later);
        check(!first.DescribeContext().Contains("next-turn.txt"), "attachment edits during execution do not mutate the already submitted request context");
        store.Select(a1.Id); store.Select(b1.Id);
        check(first.IsBusy && second.IsBusy && !run1.IsCompleted && !run2.IsCompleted,
            "two independent requests run concurrently and selection does not cancel either");
        p2.Complete.SetResult("Beta reply"); await run2;
        check(first.IsBusy && !second.IsBusy && second.History.Last().Text == "Beta reply" && !first.History.Any(message => message.Text == "Beta reply"),
            "background completion stops only its own spinner and writes only its own transcript");
        await first.RunAsync("取消", "用户"); await run1;
        check(!first.IsBusy && p1.Cancelled == 1 && second.History.Last().Text == "Beta reply",
            "conversation cancellation does not cancel or rewrite another conversation");
        first.Draft = "保存中的草稿"; first.SaveDraft();
        using var reloaded = Session(a1, a, store.SessionDirectory(a1.Id));
        check(reloaded.Thinking.Gear == 2 && new ThinkingPreferences(second.DataRoot).Gear == 4,
            "conversation thinking selections reload from separate durable preferences");
        check(!reloaded.IsBusy && reloaded.Draft == "保存中的草稿" && reloaded.Attachments.Count == 2 && reloaded.Attachments[0].Path == attachment &&
            reloaded.History.Any(message => message.Text == "第一条运行") && !reloaded.History.Any(message => message.Text == "第二条运行"),
            "restart restores per-conversation draft, attachments and history without replaying execution");
        store.RenameFromRequest(a2.Id, "第一句需求\n第二行"); store.RenameFromRequest(a2.Id, "后续补充");
        check(store.Chats.Single(chat => chat.Id == a2.Id).Title == "第一句需求", "automatic title is the first submitted line and later turns cannot overwrite it");
        store.RenameFromRequest(b2.Id, " \n\n 第一段 \n 后续段落");
        check(store.Chats.Single(chat => chat.Id == b2.Id).Title == "第一段", "leading blank lines do not prevent a message from supplying its default title");
        store.RenameChat(a2.Id, "新对话"); store.RenameFromRequest(a2.Id, "不要覆盖手动标题");
        check(new ProjectConversationStore(data).Chats.Single(chat => chat.Id == a2.Id).Title == "新对话", "manual titles including the default label survive reload and subsequent submissions");
        try { store.RenameChat(a2.Id, " \n "); throw new Exception("Empty title accepted"); }
        catch (ArgumentException) { check(store.Chats.Single(chat => chat.Id == a2.Id).Title == "新对话", "invalid rename preserves the saved title"); }
        if (OperatingSystem.IsWindows())
        {
            using var lockedCatalog = new FileStream(Path.Combine(data, "projects.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
            try { store.Select(b1.Id, b2.Id); throw new Exception("Locked catalog was replaced"); }
            catch (IOException) { check(store.Chats.Any(chat => chat.Id == b2.Id), "failed atomic cleanup preserves the original conversation registration"); }
        }
        store.Select(b1.Id, b2.Id);
        check(!new ProjectConversationStore(data).Chats.Any(chat => chat.Id == b2.Id) && store.SelectedChat == b1.Id, "empty registration removal and new selection are one durable catalog change");
        var legacyRoot = Path.Combine(root, "legacy-project-label");
        var legacy = new ConversationFile<ProjectCatalog>(Path.Combine(legacyRoot, "projects.json"), "fixture", long.MaxValue, _ => true);
        if (!legacy.TrySave(new([a with { Name = "旧自定义名称" }], [a1], a1.Id))) throw new IOException(legacy.Warning);
        check(new ProjectConversationStore(legacyRoot).Projects.Single().Name == "alpha", "existing aliases display folder names without changing project identity or directory");
        var unreadable = Path.Combine(root, "unreadable-empty-chat"); Directory.CreateDirectory(unreadable); File.WriteAllText(Path.Combine(unreadable, "chat-history.json"), "not-json");
        using var uncertain = Session(a1, a, unreadable); uncertain.Bind(new(new WaitingPlanner())); uncertain.SaveDraft();
        check(!uncertain.CanDiscard, "unreadable existing history cannot be mistaken for an empty new conversation");
    }
    private static ConversationSession Session(ProjectChat chat, ProjectFolder project, string root) =>
        new(chat, project, root, new(0, 0, 1600, 1000), () => DesktopState.Initial,
            (_, _, _, _, _) => throw new InvalidOperationException("No actions are allowed in this concurrency fixture."));
    private sealed class WaitingPlanner(Func<string>? effort = null) : IPlanner
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<string> Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Cancelled;
        internal string? RequestedEffort;
        public void CancelTask() => Cancelled++;
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            RequestedEffort = effort?.Invoke();
            Started.TrySetResult(); return new(await Complete.Task.WaitAsync(cancellation), []);
        }
    }
}
