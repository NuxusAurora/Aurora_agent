using ClearDesk.Core;
using ClearDesk.Desktop;

internal static class ProjectConversationChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var data = Path.Combine(root, "project-chats");
        var store = new ProjectConversationStore(data);
        var a = store.AddProject("Alpha", Path.Combine(root, "alpha"));
        var b = store.AddProject("Beta", Path.Combine(root, "beta"));
        var a1 = store.AddChat(a.Id); var a2 = store.AddChat(a.Id); var b1 = store.AddChat(b.Id); var b2 = store.AddChat(b.Id);
        check(store.Projects.Count == 2 && store.Chats.Count == 4 && Directory.Exists(a.Directory) && Directory.Exists(b.Directory),
            "multiple real project folders each own multiple distinct conversations");
        store.Select(a1.Id); store.RenameFromRequest(a1.Id, "第一条真实需求");
        var restored = new ProjectConversationStore(data);
        check(restored.SelectedChat == a1.Id && restored.Chats.Single(chat => chat.Id == a1.Id).Title == "第一条真实需求" &&
            restored.SessionDirectory(a1.Id) != restored.SessionDirectory(a2.Id), "project/chat identities, selection and names survive reload in separate storage");
        try { store.AddProject("根目录", Path.GetPathRoot(root)!); throw new Exception("Root accepted"); }
        catch (ArgumentException) { check(true, "project selection rejects a whole disk root"); }
        var failedPath = Path.Combine(root, "project-store-not-directory"); File.WriteAllText(failedPath, "fixture");
        var failed = new ProjectConversationStore(failedPath);
        try { failed.AddProject("未保存", Path.Combine(root, "unsaved-project")); throw new Exception("Save accepted"); }
        catch (IOException) { check(failed.Projects.Count == 0, "failed project persistence does not publish a fake in-memory entry"); }

        using var first = Session(a1, a, store.SessionDirectory(a1.Id));
        using var second = Session(b1, b, store.SessionDirectory(b1.Id));
        var p1 = new WaitingPlanner(); var p2 = new WaitingPlanner();
        first.Bind(new(p1)); second.Bind(new(p2));
        first.Draft = "Alpha draft"; first.SaveDraft(); second.Draft = "Beta draft"; second.SaveDraft();
        var attachment = Path.Combine(a.Directory, "sample.txt"); File.WriteAllText(attachment, "attachment fixture");
        first.AddAttachment(attachment);
        check(first.Attachments.Count == 1 && second.Attachments.Count == 0 && first.DescribeContext().Contains(a.Directory.Replace("\\", "\\\\")),
            "attachments and actual working-directory context stay inside the owning conversation");
        var run1 = first.RunAsync("第一条运行", "用户"); var run2 = second.RunAsync("第二条运行", "用户");
        await Task.WhenAll(p1.Started.Task, p2.Started.Task).WaitAsync(TimeSpan.FromSeconds(3));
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
        check(!reloaded.IsBusy && reloaded.Draft == "保存中的草稿" && reloaded.Attachments.Count == 2 && reloaded.Attachments[0].Path == attachment &&
            reloaded.History.Any(message => message.Text == "第一条运行") && !reloaded.History.Any(message => message.Text == "第二条运行"),
            "restart restores per-conversation draft, attachments and history without replaying execution");
    }
    private static ConversationSession Session(ProjectChat chat, ProjectFolder project, string root) =>
        new(chat, project, root, new(0, 0, 1600, 1000), () => DesktopState.Initial,
            (_, _, _, _, _) => throw new InvalidOperationException("No actions are allowed in this concurrency fixture."));
    private sealed class WaitingPlanner : IPlanner
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<string> Complete { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Cancelled;
        public void CancelTask() => Cancelled++;
        public async Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        {
            Started.TrySetResult(); return new(await Complete.Task.WaitAsync(cancellation), []);
        }
    }
}
