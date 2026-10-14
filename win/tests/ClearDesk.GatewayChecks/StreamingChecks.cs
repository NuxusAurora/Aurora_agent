using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class StreamingChecks
{
    public static async Task Run(string directory, Action<bool, string> check)
    {
        Directory.CreateDirectory(directory);
        using var handler = new Handler();
        var options = new GatewayOptions(Path.Combine(directory, "gateway"), TokenLedger.Secret(), TokenLedger.Secret(), new("https://provider.invalid/"));
        await using var app = Aurora.Gateway.Program.Build(options, upstream: handler);
        app.Urls.Clear(); app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
        try
        {
            var ledger = app.Services.GetRequiredService<TokenLedger>();
            var issued = ledger.Issue(new("stream fixture", 10000000, 1, ["light"]));
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var client = new GatewayClient(http, new(app.Urls.Single()), issued.Token);
            var input = new GatewayRequest("添加时钟", "light", DesktopState.Initial, new(0, 0, 1600, 1000), "[]", "", "", DockSettings.AllowedItems,
                LocalToolsAvailable: true, NativeToolsAvailable: true, DesktopCreationAvailable: true, TaskExecutionAvailable: true);
            var activities = new List<string>();
            var firstDelta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Pause = true;
            var pending = client.PlanAsync(input, default, value => { activities.Add(value); if (value == "正在理解你的要求…") firstDelta.TrySetResult(); });
            await firstDelta.Task.WaitAsync(TimeSpan.FromSeconds(5));
            check(!pending.IsCompleted && handler.RequestedStream, "provider and gateway deliver activity before final completion");
            handler.Release.TrySetResult();
            var reply = await pending;
            check(reply.Plan.Reply == "完成" && reply.UsedTokens == 3 && activities.Contains("正在检查操作计划…"), "fragmented SSE content is privately assembled and validated with actual usage");
            check(activities.All(value => !value.Contains("PRIVATE") && !value.Contains("actions")), "reasoning and partial plan JSON never enter progress");
            check(ledger.Inspect(issued.Token).ReservedTokens == 0 && ledger.Inspect(issued.Token).UsedTokens == 3, "stream settles provider usage and releases reservation");
            handler.Pause = false;

            handler.Mode = "tools";
            var tools = await client.PlanAsync(input, default, _ => { });
            check(tools.ToolCalls is [{ Name: "read_file", Id: "tool-1" }] && tools.ToolCalls[0].Instruction == "{\"path\":\"fixture.txt\"}" &&
                tools.ProviderContinuation is { Length: > 0 }, "fragmented tool identity, arguments and private reasoning continuation survive streaming");
            handler.Mode = "deepseek";
            check((await client.PlanAsync(input, default, _ => { })).UsedTokens == 3, "DeepSeek usage on the finishing content chunk is accepted");

            foreach (var mode in new[] { "truncated", "bad-usage", "length", "bad-index", "provider-error" })
            {
                handler.Mode = mode;
                try { await client.PlanAsync(input, default, _ => { }); throw new Exception("Expected rejected stream: " + mode); }
                catch (InvalidOperationException) { check(true, "stream failure returns no executable plan: " + mode); }
                check(ledger.Inspect(issued.Token).ReservedTokens == 0, "failed stream releases reservation: " + mode);
            }
            handler.Mode = "content";
            var legacy = await client.PlanAsync(input, default);
            check(!handler.RequestedStream && legacy.Plan.Reply == "完成", "clients without stream negotiation preserve the JSON endpoint");
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(app.Urls.Single()), "/v1/plan"));
            request.Headers.Authorization = new("Bearer", issued.Token); request.Headers.Accept.Add(new(GatewayStreaming.MediaType));
            request.Content = JsonContent.Create(input, options: JsonData.Options);
            using var response = await http.SendAsync(request);
            var wire = await response.Content.ReadAsStringAsync();
            check(response.Headers.GetValues("X-Accel-Buffering").Single() == "no" && !wire.Contains("PRIVATE"),
                "gateway disables proxy buffering and never publishes private reasoning bytes");
            using var denied = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(app.Urls.Single()), "/v1/plan"));
            denied.Headers.Authorization = new("Bearer", "invalid"); denied.Headers.Accept.Add(new(GatewayStreaming.MediaType));
            denied.Content = JsonContent.Create(input, options: JsonData.Options);
            using var denial = await http.SendAsync(denied);
            check(denial.StatusCode == HttpStatusCode.Unauthorized && denial.Content.Headers.ContentType?.MediaType != GatewayStreaming.MediaType,
                "authentication fails before streaming headers or model use");
            var callsBeforeRefusal = handler.Calls;
            var empty = ledger.Issue(new("empty stream fixture", 0, 1, ["light"]));
            try { await new GatewayClient(http, new(app.Urls.Single()), empty.Token).PlanAsync(input, default, _ => { }); throw new Exception("Expected quota refusal"); }
            catch (InvalidOperationException error) { check(error.Message.Contains("额度不足"), "streamed quota refusal retains actionable client feedback"); }
            try { await client.PlanAsync(input with { Variant = "pro" }, default, _ => { }); throw new Exception("Expected variant refusal"); }
            catch (InvalidOperationException error) { check(error.Message.Contains("档位"), "streamed permission refusal retains actionable client feedback"); }
            check(handler.Calls == callsBeforeRefusal, "streamed quota and permission failures never start a paid provider request");
            handler.Pause = true; handler.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelProgress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancellation = new CancellationTokenSource();
            var cancelled = client.PlanAsync(input, cancellation.Token, value => { if (value == "正在理解你的要求…") cancelProgress.TrySetResult(); });
            await cancelProgress.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            try { await cancelled; throw new Exception("Expected stream cancellation"); }
            catch (OperationCanceledException) { check(true, "cancelling an active streaming body immediately returns no plan"); }
            for (var attempt = 0; ledger.Inspect(issued.Token).ReservedTokens != 0 && attempt < 100; attempt++) await Task.Delay(20);
            check(ledger.Inspect(issued.Token).ReservedTokens == 0, "stream disconnect cancels the upstream reader and releases its reservation");
        }
        finally { await app.StopAsync(); }
    }
    private static string Chunk(object delta, string? finish = null, object? usage = null, int index = 0) =>
        "data: " + JsonSerializer.Serialize(new { choices = new[] { new { index, delta, finish_reason = finish } }, usage }) + "\n\n";
    private static readonly object Meter = new { prompt_tokens = 1, completion_tokens = 2, total_tokens = 3 };
    private sealed class Handler : HttpMessageHandler
    {
        public string Mode = "content"; public bool Pause, RequestedStream; public int Calls;
        public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            if (ModelMetadataFixture.IsRequest(request)) return ModelMetadataFixture.Reply();
            Calls++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            RequestedStream = body.RootElement.GetProperty("stream").GetBoolean();
            if (!RequestedStream) return new(HttpStatusCode.OK) { Content = JsonContent.Create(new
            {
                choices = new[] { new { finish_reason = "stop", message = new { content = "{\"reply\":\"完成\",\"actions\":[],\"task_complete\":true}" } } }, usage = Meter
            }) };
            if (!body.RootElement.GetProperty("stream_options").GetProperty("include_usage").GetBoolean()) throw new Exception("Usage not requested");
            var prefix = Chunk(new { reasoning_content = "PRIVATE REASONING" });
            var content = "{\"reply\":\"完成\",\"actions\":[],\"task_complete\":true}";
            var wire = prefix;
            if (Mode == "tools")
            {
                wire += Chunk(new { tool_calls = new[] { new { index = 0, id = "tool-1", type = "function", function = new { name = "read_file", arguments = "{\"path\":" } } } });
                wire += Chunk(new { tool_calls = new[] { new { index = 0, function = new { arguments = "\"fixture.txt\"}" } } } }, "tool_calls");
            }
            else
            {
                wire += Chunk(new { content = content[..10] }, index: Mode == "bad-index" ? 1 : 0);
                wire += Chunk(new { content = content[10..] }, Mode == "length" ? "length" : "stop", Mode == "deepseek" ? Meter : null);
            }
            if (Mode != "deepseek") wire += "data: " + JsonSerializer.Serialize(new { choices = Array.Empty<object>(), usage = Mode == "bad-usage" ? new { prompt_tokens = 1, completion_tokens = 2, total_tokens = -1 } : Meter }) + "\n\n";
            if (Mode == "provider-error") wire += "data: {\"error\":{\"message\":\"PRIVATE provider failure\"}}\n\n";
            if (Mode != "truncated") wire += "data: [DONE]\n\n";
            return new(HttpStatusCode.OK) { Content = new StreamContent(new FragmentStream(Encoding.UTF8.GetBytes(wire), Encoding.UTF8.GetByteCount(prefix), Pause ? Release.Task : Task.CompletedTask))
                { Headers = { ContentType = new("text/event-stream") } } };
        }
    }
    private sealed class FragmentStream(byte[] data, int gateAt, Task gate) : Stream
    {
        private int _offset;
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => _offset; set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellation = default)
        {
            if (_offset >= gateAt) await gate.WaitAsync(cancellation);
            var count = Math.Min(Math.Min(buffer.Length, 17), data.Length - _offset);
            data.AsMemory(_offset, count).CopyTo(buffer); _offset += count; return count;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
