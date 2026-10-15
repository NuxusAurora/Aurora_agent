using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Gateway;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class EditRecoveryChecks
{
    public static async Task Run(string root)
    {
        Directory.CreateDirectory(root); var checks = new List<string>();
        void Check(bool value, string label) { if (!value) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); }
        void Reject(Action action, string label)
        { try { action(); throw new Exception("Expected rejection: " + label); } catch (Exception error) when (error is ArgumentException or InvalidDataException) { Check(true, label); } }
        var edit = new LocalToolCall("edit", "edit_file", "{\"path\":\"target.txt\",\"old_text\":\"missing\",\"new_text\":\"fixed\"}");
        var conflict = new LocalToolResult(edit.Id, false, "file unchanged", FailureKind: "edit_conflict");
        LocalToolTurn[] pending = [new([edit], [conflict])];
        LocalTools.ValidateHistory(pending);
        Check(ToolFailurePolicy.Inspect(pending) is { CanUseTools: true, PendingEdit: not null }, "confirmed edit conflict is recoverable");
        var read = new LocalToolCall("read", "read_file", "{\"path\":\"target.txt\"}");
        var otherRead = read with { Instruction = "{\"path\":\"other.txt\"}" };
        Reject(() => ToolFailurePolicy.ValidateNext(pending, [edit]), "conflict cannot directly retry modification");
        Reject(() => ToolFailurePolicy.ValidateNext(pending, [otherRead]), "reading unrelated file cannot discharge conflict");
        Reject(() => ToolFailurePolicy.ValidateNext(pending, [read, edit]), "same batch cannot read then guess a replacement");
        var recovered = pending.Append(new([read], [new(read.Id, true, "observed")])).ToArray();
        Check(ToolFailurePolicy.Inspect(recovered).PendingEdit is null, "successful same-file observation clears recovery gate");
        foreach (var kind in new string?[] { "denied", "policy", "unavailable", "timeout", "execution", null })
        {
            var blocked = new[] { new LocalToolTurn([edit], [conflict with { FailureKind = kind }]), new([read], [new(read.Id, true, "observed")]) };
            Check(!ToolFailurePolicy.Inspect(blocked).CanUseTools, "read cannot bypass terminal failure: " + (kind ?? "legacy"));
        }
        Reject(() => LocalTools.ValidateHistory([new([read], [conflict with { Id = read.Id }])]), "conflict type cannot be forged for another tool");
        Reject(() => LocalTools.ValidateHistory([new([read], [conflict with { Id = read.Id, FailureKind = "not_executed" }])]), "orphan skipped marker is rejected");
        var journalRoot = Path.Combine(root, "journal"); var journal = new TaskJournal(journalRoot);
        journal.Start("edit"); journal.Before(edit); journal.After(conflict, "");
        var restored = new TaskJournal(journalRoot); restored.Resume();
        Check(restored.Current?.NeedsObservation == true && restored.IsFreshObservation(read, root) && !restored.IsFreshObservation(otherRead, root), "restart retains exact-file recheck requirement");
        restored.Before(read); restored.After(new(read.Id, true, "observed"), ""); restored.Observed();
        Check(restored.Current?.NeedsObservation == false, "successful recheck clears persisted observation requirement");
        foreach (var mode in new[] { "missing", "ambiguous", "skip-read", "wrong-file", "premature-finish" })
        {
            var directory = Path.Combine(root, mode);
            using var provider = new Provider(mode);
            await using var app = Aurora.Gateway.Program.Build(new(Path.Combine(directory, "gateway"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/")), upstream: provider);
            app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
            try
            {
                var token = app.Services.GetRequiredService<TokenLedger>().Issue(new("edit fixture", 10000000, 1, ["pro"]));
                using var http = new HttpClient();
                using var runtime = new NativeToolRuntime(Path.Combine(directory, "runtime"));
                File.WriteAllText(Path.Combine(runtime.Workspace, "target.txt"), "same same");
                var planner = new GatewayPlanner(new(http, new(app.Urls.Single()), token.Token), Path.Combine(directory, "planner"), () => AgentVariant.Pro, tools: runtime);
                if (mode is "skip-read" or "wrong-file" or "premature-finish")
                {
                    try { await planner.PlanAsync("修改target.txt", DesktopState.Initial, new(0, 0, 1600, 1000), default, _ => { }); throw new Exception("Expected recovery gate"); }
                    catch (InvalidOperationException error) { Check(error.Message.Contains("读回"), "HTTP blocks bypass of conflict recheck: " + mode); }
                    Check(File.ReadAllText(Path.Combine(runtime.Workspace, "target.txt")) == "same same" && !File.Exists(Path.Combine(runtime.Workspace, "must-not-run.txt")), "blocked recovery leaves files unchanged: " + mode);
                    continue;
                }
                var plan = await planner.PlanAsync("将target.txt内容改为fixed并读回验证", DesktopState.Initial, new(0, 0, 1600, 1000), default, _ => { });
                Check(plan.Reply == "verified" && File.ReadAllText(Path.Combine(runtime.Workspace, "target.txt")) == "fixed", "edit conflict rereads and corrects without ending task: " + mode);
                Check(!File.Exists(Path.Combine(runtime.Workspace, "must-not-run.txt")), "rest of failed batch remains unexecuted: " + mode);
                Check(provider.SawReadOnly && provider.SawRestoredTools, "gateway restricts read then restores tools after observation: " + mode);
                Check(provider.Turns == 5, "failed edit is not silently replayed: " + mode);
                Check(!planner.ToolExecutionSummary.Contains("未完成（edit_file）"), "recovered conflict does not leave a false final failure summary: " + mode);
            }
            finally { await app.StopAsync(); }
        }
        File.WriteAllText(Path.Combine(root, "edit-recovery.json"), JsonSerializer.Serialize(new { passed = checks.Count, checks }, JsonData.Options));
    }
    private sealed class Provider(string mode) : HttpMessageHandler
    {
        public bool SawReadOnly, SawRestoredTools; public int Turns;
        private static object Wire(string id, string name, object arguments) => new { id, type = "function", function = new { name, arguments = JsonSerializer.Serialize(arguments) } };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation)); var root = body.RootElement;
            var names = root.TryGetProperty("tools", out var tools) ? tools.EnumerateArray().Select(t => t.GetProperty("function").GetProperty("name").GetString()).ToArray() : [];
            var turn = Turns++;
            if (turn == 1)
            {
                SawReadOnly = names.SequenceEqual(["read_file"]);
                if (!SawReadOnly) throw new Exception("Conflict should allow same-file read instead of disabling all tools");
            }
            if (turn == 2) SawRestoredTools = names.Contains("edit_file");
            object[] calls = turn switch
            {
                0 => [Wire("wrong_edit", "edit_file", new { path = "target.txt", old_text = mode == "missing" ? "absent" : "same", new_text = "fixed" }), Wire("skipped_write", "write_file", new { path = "must-not-run.txt", content = "bad", overwrite = false })],
                1 when mode == "skip-read" => [Wire("bypass_edit", "edit_file", new { path = "target.txt", old_text = "same same", new_text = "bad" })],
                1 when mode == "wrong-file" => [Wire("wrong_read", "read_file", new { path = "other.txt" })],
                1 when mode == "premature-finish" => [],
                1 => [Wire("fresh_read", "read_file", new { path = "target.txt" })],
                2 => [Wire("corrected_edit", "edit_file", new { path = "target.txt", old_text = "same same", new_text = "fixed" })],
                3 => [Wire("verify_read", "read_file", new { path = "target.txt" })],
                _ => []
            };
            object choice = calls.Length > 0 ? new { finish_reason = "tool_calls", message = new { content = (string?)null, tool_calls = calls } }
                : new { finish_reason = "stop", message = new { content = "{\"reply\":\"verified\",\"actions\":[],\"task_complete\":true,\"memory_changes\":[]}" } };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { choice }, usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 } }) };
        }
    }
}
