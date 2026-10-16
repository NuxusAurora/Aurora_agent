using System.Net;
using System.Text.Json;
using ClearDesk.Desktop;

internal static class ClientVersionReportChecks
{
    internal static async Task Run()
    {
        var checks = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
        using var handler = new Handler();
        using var http = new HttpClient(handler);
        using var reporter = new ClientVersionReporter(new(2, 0, 9));
        var first = new GatewaySettings(new("https://gateway.example/"), "fixture-one");
        reporter.Observe(http, first); reporter.Observe(http, first);
        Check(handler.Calls == 1 && handler.Path == "/api/v1/aurora/client-version" && handler.Version == "2.0.9" && handler.Token == "Bearer fixture-one",
            "running assembly version sent once with current credential to its configured origin");
        Check(handler.Origin == "https://gateway.example" && handler.Fields == 1,
            "report includes only version; no account ID, path, device fingerprint or conversation");
        handler.Status = HttpStatusCode.ServiceUnavailable;
        var second = first with { Token = "fixture-two" };
        reporter.Observe(http, second); handler.Status = HttpStatusCode.OK; reporter.Observe(http, second);
        Check(handler.Calls == 3, "failed optional report does not escape and can retry on next account check");
        handler.Block = true;
        var third = first with { Token = "fixture-three" };
        reporter.Observe(http, third); reporter.Observe(http, third);
        Check(handler.Calls == 4, "in-flight report is deduplicated");
        reporter.Dispose(); await handler.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
        reporter.Observe(http, third);
        Check(handler.Calls == 4, "exit cancels pending report and prevents resurrection");
        Console.WriteLine($"{checks} client version reporting checks passed.");
    }
    private sealed class Handler : HttpMessageHandler
    {
        internal int Calls, Fields;
        internal string? Path, Version, Token, Origin;
        internal HttpStatusCode Status = HttpStatusCode.OK;
        internal bool Block;
        internal TaskCompletionSource Cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; Path = request.RequestUri!.AbsolutePath; Token = request.Headers.Authorization?.ToString();
            Origin = request.Headers.GetValues("Origin").Single();
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Version = json.RootElement.GetProperty("version").GetString(); Fields = json.RootElement.EnumerateObject().Count();
            if (Block)
            {
                try { await Task.Delay(Timeout.Infinite, token); }
                catch (OperationCanceledException) { Cancelled.TrySetResult(); throw; }
            }
            return new(Status);
        }
    }
}
