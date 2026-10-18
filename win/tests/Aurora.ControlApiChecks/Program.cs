using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using Aurora.ControlApi;

var checks = new List<string>();
void Check(bool valid, string name) { if (!valid) throw new Exception(name); checks.Add(name); Console.WriteLine("PASS " + name); }
var backend = new Backend();
await using var host = await ControlApiHost.StartAsync(backend);
using var client = new HttpClient { BaseAddress = new(host.Endpoint) };
Check((await client.GetAsync("/v1/info")).StatusCode == HttpStatusCode.Unauthorized, "all routes require a bearer token before backend execution");
Check(backend.Executions == 0, "unauthenticated requests execute nothing");
client.DefaultRequestHeaders.Authorization = new("Bearer", host.Token);
Check((await client.GetAsync("/v1/info")).IsSuccessStatusCode, "authenticated discovery is available");
Check(JsonDocument.Parse(await client.GetStringAsync("/v1/capabilities")).RootElement.GetArrayLength() == 5, "capability discovery returns the registered JSON body");
using (var origin = new HttpRequestMessage(HttpMethod.Get, "/v1/info"))
{
    origin.Headers.Add("Origin", "https://example.test");
    Check((await client.SendAsync(origin)).StatusCode == HttpStatusCode.Forbidden, "browser origins cannot borrow local authority");
}
using (var rebound = new HttpRequestMessage(HttpMethod.Get, "/v1/info"))
{
    rebound.Headers.Host = "localhost";
    Check((await client.SendAsync(rebound)).StatusCode == HttpStatusCode.Forbidden, "host rebinding is rejected");
}
using (var wrong = new HttpRequestMessage(HttpMethod.Get, "/v1/info?token=" + host.Token))
{
    wrong.Headers.Authorization = new("Bearer", "wrong");
    Check((await client.SendAsync(wrong)).StatusCode == HttpStatusCode.Unauthorized, "query token does not authorize");
}
async Task<HttpResponseMessage> Submit(string json, string? key = null)
{
    var request = new HttpRequestMessage(HttpMethod.Post, "/v1/operations") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    if (key is not null) request.Headers.Add("Idempotency-Key", key);
    return await client.SendAsync(request);
}
var first = await Submit("""{"operation":"echo","arguments":{"text":"hello"}}""", "same");
Check(first.StatusCode == HttpStatusCode.Accepted, "submission accepts an observed job");
var firstJob = await JsonDocument.ParseAsync(await first.Content.ReadAsStreamAsync());
var id = firstJob.RootElement.GetProperty("id").GetString()!;
var duplicate = await Submit("""{ "arguments":{ "text":"hello" }, "operation":"echo" }""", "same");
var duplicateJob = await JsonDocument.ParseAsync(await duplicate.Content.ReadAsStreamAsync());
Check(duplicateJob.RootElement.GetProperty("id").GetString() == id, "canonical idempotency reuses the same execution");
Check((await Submit("""{"operation":"echo","arguments":{"text":"different"}}""", "same")).StatusCode == HttpStatusCode.Conflict, "conflicting idempotency cannot replay");
Check((await Submit("""{"operation":"echo","arguments":{"text":"ok","extra":true}}""")).StatusCode == HttpStatusCode.BadRequest, "unknown operation fields execute nothing");
Check((await Submit("""{"operation":"echo","arguments":{"text":"one","text":"two"}}""")).StatusCode == HttpStatusCode.BadRequest, "duplicate nested JSON fields are rejected");
Check((await Submit("""{"operation":"echo","arguments":{"text":1}}""")).StatusCode == HttpStatusCode.BadRequest, "typed operation schema is enforced");
Check((await Submit("""{"operation":"echo","target":{"mode":"admin"},"arguments":{"text":"x"}}""")).StatusCode == HttpStatusCode.BadRequest, "target cannot invent an elevated mode");
async Task<JsonElement> Wait(string jobId)
{
    for (var i = 0; i < 100; i++)
    {
        var data = JsonDocument.Parse(await client.GetStringAsync("/v1/jobs/" + jobId)).RootElement.Clone();
        if (data.GetProperty("state").GetString() is "succeeded" or "failed" or "cancelled") return data;
        await Task.Delay(20);
    }
    throw new Exception("Job timed out");
}
var completed = await Wait(id);
Check(completed.GetProperty("state").GetString() == "succeeded" && completed.GetProperty("result").GetProperty("text").GetString() == "hello" && backend.Executions == 1, "actual result and a single side effect are recorded");
var pending = await Submit("""{"operation":"wait","arguments":{}}""");
var pendingId = JsonDocument.Parse(await pending.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString()!;
await backend.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
var waitingState = JsonDocument.Parse(await client.GetStringAsync("/v1/jobs/" + pendingId)).RootElement;
Check(waitingState.GetProperty("state").GetString() == "awaiting_user", "real waiting interaction is observable");
await client.PostAsync("/v1/jobs/" + pendingId + "/cancel", null);
Check((await Wait(pendingId)).GetProperty("state").GetString() == "cancelled", "explicit cancellation reaches the real operation");
Check((await client.GetStringAsync("/v1/openapi.json")).Contains("echo") && !(await client.GetStringAsync("/v1/openapi.json")).Contains(host.Token), "OpenAPI includes registered operations without secrets");
var specification=JsonDocument.Parse(await client.GetStringAsync("/v1/openapi.json")).RootElement;
Check(specification.GetProperty("paths").GetProperty("/v1/operations").GetProperty("post").TryGetProperty("requestBody",out _) &&
    specification.GetProperty("components").TryGetProperty("securitySchemes",out _) &&
    specification.GetProperty("paths").GetProperty("/v1/jobs/{id}").TryGetProperty("delete",out _),
    "OpenAPI keyword spelling and lifecycle routes match the callable API");
Check((await client.GetAsync("/v1/capabilities?mode=light&mode=pro")).StatusCode==HttpStatusCode.BadRequest &&
    (await client.GetAsync("/v1/capabilities?conversation_id=ignored")).StatusCode==HttpStatusCode.BadRequest,"ambiguous target queries cannot be silently ignored");
Check((await client.DeleteAsync("/v1/jobs/"+id)).StatusCode==HttpStatusCode.NoContent &&
    (await Submit("""{"operation":"echo","arguments":{"text":"hello"}}""","same")).StatusCode==HttpStatusCode.Gone &&
    backend.Executions==2,"released records retain replay protection instead of repeating side effects");
async Task<JsonElement> Run(string operation)
{
    using var submitted=await Submit(JsonSerializer.Serialize(new{operation,arguments=new{}}));
    var job=JsonDocument.Parse(await submitted.Content.ReadAsStringAsync()).RootElement;
    return await Wait(job.GetProperty("id").GetString()!);
}
var partial=await Run("partial");
Check(partial.GetProperty("state").GetString()=="failed"&&partial.GetProperty("result").GetProperty("completed").GetInt32()==1,
    "partial completion preserves observed effects without claiming success");
var errorJob=await Run("error");
Check(errorJob.GetProperty("state").GetString()=="failed"&&!errorJob.GetRawText().Contains("secret-value"),"unexpected errors do not export stack traces or secret values");
var artifactJob=await Run("artifact");var artifactId=artifactJob.GetProperty("result").GetProperty("artifact").GetString();
Check((await client.GetByteArrayAsync("/v1/jobs/"+artifactJob.GetProperty("id").GetString()+"/artifacts/"+artifactId)).SequenceEqual(new byte[]{1,2,3})&&
    (await client.GetAsync("/v1/jobs/"+partial.GetProperty("id").GetString()+"/artifacts/"+artifactId)).StatusCode==HttpStatusCode.NotFound,
    "artifacts belong only to the producing job");
if (OperatingSystem.IsWindows())
{
    var directory = System.IO.Path.Combine(args[0], "connection");
    using (var lease = ApiConnectionLease.Publish(directory, host))
    {
        var connection = JsonDocument.Parse(File.ReadAllText(lease.Path)).RootElement;
        Check(connection.GetProperty("token").GetString() == host.Token && connection.GetProperty("endpoint").GetString() == host.Endpoint, "same-user connection file identifies the actual listener");
        try { using var second = ApiConnectionLease.Publish(directory, host); Check(false, "duplicate instance must fail"); }
        catch (IOException) { Check(true, "a second publisher cannot replace the active descriptor"); }
        if(args.Length>1)
        {
            var start=new ProcessStartInfo(args.Length>2?args[2]:"python"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
            start.ArgumentList.Add("-B");start.ArgumentList.Add("-c");
            start.ArgumentList.Add("""
import importlib.util,sys
spec=importlib.util.spec_from_file_location('aurora_api',sys.argv[1]); module=importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
api=module.AuroraAPI(sys.argv[2]); result=api.call('echo',{'text':'python integration'},timeout=5)
assert result['result']['text']=='python integration'
assert api.events(result['id'])['events']; api.release(result['id'])
try: api.call('partial',timeout=5)
except module.AuroraApiError as error: assert error.job['result']['completed']==1
else: raise AssertionError('partial result claimed success')
result=api.call('artifact',timeout=5); assert api.artifact(result['id'],result['result']['artifact'])==bytes([1,2,3])
try: api.submit('echo',mode='admin')
except ValueError: pass
else: raise AssertionError('invalid target accepted')
print('PY_CLIENT_OK')
""");
            start.ArgumentList.Add(System.IO.Path.GetFullPath(args[1]));start.ArgumentList.Add(lease.Path);
            using var process=Process.Start(start)!;var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var output=await stdout;var diagnostic=await stderr;
            if(process.ExitCode!=0)throw new Exception("Python client integration failed: "+diagnostic);
            Check(output.Trim()=="PY_CLIENT_OK","stdlib Python client discovers and executes real jobs, partial results, events, releases, and artifacts");
        }
    }
    Check(!File.Exists(System.IO.Path.Combine(directory, "connection.json")), "disposing only the owning instance removes its connection file");
    var malformed=ApiConnectionLease.Publish(directory,host);File.WriteAllText(malformed.Path,"[]");malformed.Dispose();
    using(var successor=ApiConnectionLease.Publish(directory,host))
        Check(JsonDocument.Parse(File.ReadAllText(successor.Path)).RootElement.GetProperty("instance_id").GetString()==host.InstanceId,
            "a malformed descriptor cannot prevent releasing the instance lease");
}
await host.DisposeAsync();
try { await client.GetAsync("/v1/info"); Check(false,"disposed listener remained reachable"); }
catch(HttpRequestException) { Check(true,"host disposal closes the actual listener"); }
Console.WriteLine($"{checks.Count} API checks passed.");

sealed class Backend : IControlApiBackend
{
    public int Executions;
    public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<IReadOnlyList<ApiOperation>> DescribeAsync(ApiTarget? target, CancellationToken cancellation)
        => Task.FromResult<IReadOnlyList<ApiOperation>>([
            new("echo", "echo", ApiJson.Schema(new { type="object", additionalProperties=false, properties=new { text=new { type="string" } }, required=new[]{"text"} })),
            ..new[]{"wait","partial","error","artifact"}.Select(name=>new ApiOperation(name,name,ApiJson.Schema(new { type="object", additionalProperties=false, properties=new { } })))]);
    public async Task<object?> ExecuteAsync(ApiRequest request, ApiExecutionContext context, CancellationToken cancellation)
    {
        Interlocked.Increment(ref Executions);
        if (request.Operation == "wait") { context.AwaitingUser(); Started.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, cancellation); }
        if (request.Operation == "partial") return new ApiOutcome(new{completed=1},false);
        if (request.Operation == "error") throw new InvalidOperationException("secret-value");
        if (request.Operation == "artifact") return new{artifact=context.PublishArtifact("application/octet-stream",[1,2,3])};
        return request.Arguments.Clone();
    }
}
