using Aurora.Recovery;

internal static class SelectiveRecoveryChecks
{
    internal static async Task RunAsync(string root, Action<bool, string> check)
    {
        var codec = new Codec(); var authCount = 0;
        Task Authenticate(string password, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested(); authCount++;
            return password == "FixturePassword!" ? Task.CompletedTask : Task.FromException(new UnauthorizedAccessException("fixture denied"));
        }
        async Task Reject(Func<Task> action, string label)
        {
            var rejected = false;
            try { await action(); }
            catch (Exception error) when (error is ArgumentException or RecoveryAuthenticationException or OperationCanceledException) { rejected = true; }
            check(rejected, label);
        }
        var directory = Path.Combine(root, "selective"); var adapter = new Target();
        void Change(RecoveryJournal journal, string target, byte value)
        {
            var id = journal.Begin(target, "fixture " + target); adapter.Values[target] = [value]; journal.Complete(id);
        }
        using (var journal = new RecoveryJournal(directory, codec, Authenticate))
        {
            journal.Register("tracked", adapter);
            Change(journal, "tracked:a", 2); Change(journal, "tracked:A", 3);
            Change(journal, "tracked:b", 4); Change(journal, "tracked:c", 5);
            journal.RecordIrreversible("fixture external action"); adapter.Reset();
            var choices = journal.Choices;
            check(choices.Count(choice => choice.CanRestore) == 3 && choices.Single(choice => choice.Target.Equals("tracked:a", StringComparison.OrdinalIgnoreCase)).Records == 2,
                "selection groups complete target history with case-insensitive identities");
            check(choices.Count(choice => !choice.CanRestore) == 1 && adapter.Reads.Count == 0 && adapter.Writes.Count == 0 && authCount == 0,
                "choice metadata exposes no snapshots and does not access targets or authentication");
            choices[0] = new("invented:target", "invented", 1, 0, true);
            check(!journal.Choices.Any(choice => choice.Target == "invented:target"), "choice arrays are detached from journal state");
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", [], default), "empty selection rejected");
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", [" "], default), "blank selection rejected");
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a", "tracked:missing"], default), "unknown target rejects entire selection");
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", [journal.Choices.Single(choice => !choice.CanRestore).Target], default), "irreversible operation cannot be selected for replay");
            check(authCount == 0 && adapter.Reads.Count == 0 && adapter.Writes.Count == 0, "invalid selections never authenticate or access targets");
            await Reject(() => journal.RestoreSelectedAsync("wrong", ["tracked:a", "tracked:b"], default), "selected replay requires the same current-account password gate");
            check(authCount == 1 && adapter.Reads.Count == 0 && adapter.Writes.Count == 0 && adapter.Values["tracked:a"][0] == 3,
                "wrong password prevents every selected target read and write");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a"], cancelled.Token), "cancelled selected replay rejected before authentication");
            check(authCount == 1 && adapter.Reads.Count == 0, "pre-cancelled selection performs no target access");
            var selected = new List<string> { "tracked:a", "tracked:A" };
            var report = await journal.RestoreSelectedAsync("FixturePassword!", selected, default);
            check(report.Restored == 2 && adapter.Values["tracked:a"][0] == 1 && adapter.Writes.SequenceEqual(new[] { "tracked:A", "tracked:a" }),
                "single target restores all its records in reverse order without duplicate replay");
            check(adapter.Reads.All(target => target.Equals("tracked:a", StringComparison.OrdinalIgnoreCase)) && adapter.Values["tracked:b"][0] == 4 && adapter.Values["tracked:c"][0] == 5,
                "unselected targets are never read or written");
            check(report.Remaining is [{ Target: "外部操作" }] && journal.Summary.Recoverable == 2 && journal.Choices.Count(choice => choice.CanRestore) == 2,
                "selected progress removes only restored targets and keeps irreversible outcomes explicit");
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a"], default), "stale restored target cannot replay again");
        }
        using (var journal = new RecoveryJournal(directory, codec, Authenticate))
        {
            journal.Register("tracked", adapter); adapter.Reset();
            check(journal.Choices.Count(choice => choice.CanRestore) == 2, "restart retains unselected targets and selected durable progress");
            var report = await journal.RestoreSelectedAsync("FixturePassword!", ["tracked:b", "tracked:c"], default);
            check(report.Restored == 2 && adapter.Values["tracked:b"][0] == 1 && adapter.Values["tracked:c"][0] == 1 && adapter.Writes.SequenceEqual(new[] { "tracked:c", "tracked:b" }),
                "multiple targets restore in global reverse order after restart");
            var all = await journal.RestoreAllAsync("FixturePassword!", default);
            check(all.Restored == 0 && all.Remaining.Length == 1 && authCount == 4, "legacy restore-all remains compatible and reauthenticates after selective replay");
        }
        adapter = new Target();
        using (var journal = new RecoveryJournal(Path.Combine(root, "selective-conflict"), codec, Authenticate))
        {
            journal.Register("tracked", adapter); Change(journal, "tracked:a", 2); Change(journal, "tracked:a", 3); Change(journal, "tracked:b", 4);
            adapter.Values["tracked:a"] = [99]; adapter.Reset();
            var report = await journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a", "tracked:b"], default);
            check(report.Restored == 1 && report.Remaining.Length == 2 && adapter.Values["tracked:a"][0] == 99 && adapter.Values["tracked:b"][0] == 1,
                "selected conflict retains current and earlier target records while independent selection restores");
            check(adapter.Reads.Count(target => target == "tracked:a") == 1 && adapter.Writes.All(target => target == "tracked:b"),
                "newest selected conflict blocks older target replay");
            _ = journal.Begin("tracked:c", "unknown interrupted"); adapter.Values["tracked:c"] = [88]; adapter.Reset();
            check(journal.Choices.Single(choice => choice.Target == "tracked:c") is { CanRestore: true, Unconfirmed: 1 }, "unconfirmed choice is visible without claiming safe replay");
            var uncertain = await journal.RestoreSelectedAsync("FixturePassword!", ["tracked:c"], default);
            check(uncertain.Restored == 0 && uncertain.Remaining.Single().Outcome.Contains("未确认") && adapter.Values["tracked:c"][0] == 88 && adapter.Writes.Count == 0,
                "selected unconfirmed result remains conservatively unchanged");
        }
        adapter = new Target();
        using (var cancellation = new CancellationTokenSource())
        using (var journal = new RecoveryJournal(Path.Combine(root, "selective-partial-cancel"), codec, Authenticate))
        {
            journal.Register("tracked", adapter); Change(journal, "tracked:a", 2); Change(journal, "tracked:b", 3); adapter.Reset();
            adapter.AfterRestore = cancellation.Cancel;
            await Reject(() => journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a", "tracked:b"], cancellation.Token), "cancel during selection ends replay after durable completed item");
            check(adapter.Values["tracked:b"][0] == 1 && adapter.Values["tracked:a"][0] == 2 && journal.Choices is [{ Target: "tracked:a" }],
                "partial cancellation retains completed progress and untouched pending selection");
            adapter.AfterRestore = null;
            check((await journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a"], default)).Restored == 1,
                "cancelled replay releases journal and semaphore for password-checked retry");
        }
        adapter = new Target(); var authEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var cancellation = new CancellationTokenSource())
        using (var journal = new RecoveryJournal(Path.Combine(root, "selective-auth-cancel"), codec, async (_, token) =>
        { authEntered.SetResult(); await Task.Delay(Timeout.Infinite, token); }))
        {
            journal.Register("tracked", adapter); Change(journal, "tracked:a", 2); adapter.Reset();
            var pending = journal.RestoreSelectedAsync("FixturePassword!", ["tracked:a"], cancellation.Token);
            await authEntered.Task; cancellation.Cancel();
            await Reject(() => pending, "cancellation during password verification aborts selective replay");
            check(adapter.Reads.Count == 0 && adapter.Writes.Count == 0 && journal.Summary.Recoverable == 1,
                "cancelled authentication never reads targets or publishes restored progress");
        }
        adapter = new Target(); var releaseAuth = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var journal = new RecoveryJournal(Path.Combine(root, "selective-snapshot"), codec, (_, _) => releaseAuth.Task))
        {
            journal.Register("tracked", adapter); Change(journal, "tracked:a", 2); Change(journal, "tracked:b", 3); adapter.Reset();
            var selection = new List<string> { "tracked:a" };
            var pending = journal.RestoreSelectedAsync("FixturePassword!", selection, default);
            selection.Clear(); selection.Add("tracked:b"); releaseAuth.SetResult();
            var report = await pending;
            check(report.Restored == 1 && adapter.Values["tracked:a"][0] == 1 && adapter.Values["tracked:b"][0] == 3 && adapter.Reads.All(target => target == "tracked:a"),
                "selection is captured before asynchronous verification and cannot be expanded by caller mutation");
        }
    }
    private sealed class Target : IRecoveryTarget
    {
        public Dictionary<string, byte[]> Values { get; } = new(StringComparer.OrdinalIgnoreCase) { ["tracked:a"] = [1], ["tracked:b"] = [1], ["tracked:c"] = [1] };
        public List<string> Reads { get; } = []; public List<string> Writes { get; } = [];
        public Action? AfterRestore { get; set; }
        public byte[]? Read(string target) { Reads.Add(target); return Values[target].ToArray(); }
        public void Restore(string target, byte[]? snapshot) { Writes.Add(target); Values[target] = snapshot!.ToArray(); AfterRestore?.Invoke(); }
        public void Reset() { Reads.Clear(); Writes.Clear(); }
    }
}
