using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aurora.Gateway;
using Aurora.Recovery;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

var root = Path.GetFullPath(args.Single()); Directory.CreateDirectory(root); var checks = new List<string>();
void Check(bool value, string label) { if (!value) throw new Exception(label); checks.Add(label); Console.WriteLine("PASS " + label); }
async Task Reject(Func<Task> action, string label)
{ try { await action(); throw new Exception("Unexpected success: " + label); } catch (Exception e) when (e is UnauthorizedAccessException or InvalidOperationException or InvalidDataException or OperationCanceledException or GatewayFailure) { Check(true, label); } }
var codec = new Codec(); var authCount = 0;
Task Authenticate(string password, CancellationToken cancellation)
{ cancellation.ThrowIfCancellationRequested(); authCount++; return password == "FixturePassword!" ? Task.CompletedTask : Task.FromException(new UnauthorizedAccessException("fixture denied")); }
var data = Path.Combine(root, "journal"); var file = Path.Combine(root, "binary.txt"); var original = new byte[] { 0xef, 0xbb, 0xbf, 65, 0, 255, 13, 10 };
File.WriteAllBytes(file, original);
using (var journal = new RecoveryJournal(data, codec, Authenticate))
{
    journal.FileChange(file, "first", [1,2,3], () => File.WriteAllBytes(file, [1,2,3]));
    journal.FileChange(file, "second", [4,5], () => File.WriteAllBytes(file, [4,5]));
    var created = Path.Combine(root, "created.txt"); journal.FileChange(created, "created", [7], () => File.WriteAllBytes(created, [7]));
    journal.RecordIrreversible("terminal side effects");
    Check(journal.Summary is { Recoverable: 3, Irreversible: 1 }, "durable changes and opaque effects are counted separately");
    await Reject(() => journal.RestoreAllAsync("wrong", default), "wrong account password prevents recovery");
    Check(File.ReadAllBytes(file).SequenceEqual(new byte[] {4,5}) && File.Exists(created), "authentication failure does not mutate any target");
    Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(data,"journal.bin"))).Contains("terminal side effects"), "journal snapshots and labels are encrypted");
}
using (var journal = new RecoveryJournal(data, codec, Authenticate))
{
    var result = await journal.RestoreAllAsync("FixturePassword!", default);
    Check(result.Restored == 3 && result.Remaining is [{ Outcome: "无法保证撤销；操作可能已执行" }], "restart loads journal and reverse replay reports opaque actions");
    Check(File.ReadAllBytes(file).SequenceEqual(original) && !File.Exists(Path.Combine(root,"created.txt")), "reverse replay restores exact binary/BOM bytes and deletes created file");
    var again = await journal.RestoreAllAsync("FixturePassword!", default); Check(again.Restored == 0, "completed restoration is idempotent and still reauthenticates");
    journal.FileChange(file, "older", [1], () => File.WriteAllBytes(file, [1]));
    journal.FileChange(file, "newer", [2], () => File.WriteAllBytes(file, [2])); File.WriteAllBytes(file, [99]);
    var other = Path.Combine(root,"independent.txt"); File.WriteAllText(other,"before"); journal.FileChange(other,"independent", Encoding.UTF8.GetBytes("after"), () => File.WriteAllText(other,"after"));
    var conflict = await journal.RestoreAllAsync("FixturePassword!", default);
    Check(conflict.Restored == 1 && File.ReadAllText(other) == "before" && File.ReadAllBytes(file)[0] == 99 && conflict.Remaining.Count(i => i.Target.EndsWith("binary.txt")) == 2,
        "third-party content and earlier target history are preserved while independent target restores");
    var pending = Path.Combine(root,"pending.txt"); File.WriteAllText(pending,"original"); _ = journal.Begin(RecoveryJournal.FileTarget(pending),"interrupted unknown"); File.WriteAllText(pending,"unknown");
    var uncertain = await journal.RestoreAllAsync("FixturePassword!", default); Check(File.ReadAllText(pending) == "unknown" && uncertain.Remaining.Any(i => i.Outcome.Contains("未确认")), "unconfirmed interrupted operation never overwrites unknown state");
    var intended = Path.Combine(root,"intended.txt"); File.WriteAllText(intended,"before"); _ = journal.Begin(RecoveryJournal.FileTarget(intended),"interrupted known", Encoding.UTF8.GetBytes("after"), true); File.WriteAllText(intended,"after");
    var intendedReport = await journal.RestoreAllAsync("FixturePassword!", default); Check(intendedReport.Restored == 1 && File.ReadAllText(intended) == "before", "known intent persisted before mutation survives interruption before completion");
    using var cancel = new CancellationTokenSource(); cancel.Cancel(); var count = authCount;
    await Reject(() => journal.RestoreAllAsync("FixturePassword!", cancel.Token), "cancelled recovery has no authorization or replay"); Check(count == authCount, "cancellation checked before authenticating");
    await Reject(() => Task.Run(() => journal.Begin(RecoveryJournal.FileTarget(Path.Combine(data,"journal.bin")),"self")), "journal cannot journal or restore its own protected data");
}
var corrupt = File.ReadAllBytes(Path.Combine(data,"journal.bin")); corrupt[^1] ^= 1; File.WriteAllBytes(Path.Combine(data,"journal.bin"),corrupt);
await Reject(() => Task.Run(() => { using var journal = new RecoveryJournal(data,codec,Authenticate); }), "tampered ciphertext is rejected without resetting the journal");
Check(File.ReadAllBytes(Path.Combine(data,"journal.bin")).SequenceEqual(corrupt), "corrupted source remains available for investigation");
await SelectiveRecoveryChecks.RunAsync(root, Check);
var toolData = Path.Combine(root,"tools");
using (var journal = new RecoveryJournal(Path.Combine(root,"failed-backup"),codec,Authenticate))
{
    var unchanged = Path.Combine(root,"blocked-write.txt");File.WriteAllText(unchanged,"before");codec.FailProtect=true;
    try { journal.FileChange(unchanged,"must backup first",Encoding.UTF8.GetBytes("after"),()=>File.WriteAllText(unchanged,"after"));Check(false,"backup failure"); }
    catch(IOException){Check(File.ReadAllText(unchanged)=="before","backup failure prevents the requested mutation");}finally{codec.FailProtect=false;}
    var fixture = new FaultTarget();journal.Register("fault",fixture);var id=journal.Begin("fault:fixture","failure retry");fixture.Value=[2];journal.Complete(id);
    var first = await journal.RestoreAllAsync("FixturePassword!",default);Check(first.Restored==0 && first.Remaining.Length==1,"adapter failure is reported with snapshot retained");
    fixture.Fail=false;var second = await journal.RestoreAllAsync("FixturePassword!",default);Check(second.Restored==1 && fixture.Value[0]==1,"failed restoration can be retried after adapter becomes available");
}
using (var journal = new RecoveryJournal(Path.Combine(toolData,"recovery"),codec,Authenticate))
using (var tools = new NativeToolRuntime(toolData, (_,_) => Task.FromResult(true), desktop: new DesktopFixture(), recovery: journal))
{
    LocalToolCall Call(string name, object arguments) => new(Guid.NewGuid().ToString("N"),name,JsonSerializer.Serialize(arguments));
    Check((await tools.ExecuteAsync("write fixture", Call("write_file",new {path="tracked.txt",content="old",overwrite=false}),default)).Success, "runtime creates file through durable journal");
    Check((await tools.ExecuteAsync("edit fixture", Call("edit_file",new {path="tracked.txt",old_text="old",new_text="new"}),default)).Success, "runtime edits file through durable journal");
    Check(!(await tools.ExecuteAsync("read recovery",Call("read_file",new {path=Path.Combine(toolData,"recovery","journal.bin")}),default)).Success, "file tool cannot read encrypted backup or journal");
    Check(!(await tools.ExecuteAsync("alter recovery",Call("write_file",new {path=Path.Combine(toolData,"recovery","journal.bin"),content="destroy",overwrite=true}),default)).Success, "file tool cannot overwrite recovery data");
    var sealedFixture=Path.Combine(root,"sealed-source-fixture");Directory.CreateDirectory(sealedFixture);
    File.WriteAllText(Path.Combine(sealedFixture,"Aurora.Recovery.csproj"),"fixture marker");
    File.WriteAllText(Path.Combine(sealedFixture,"Frozen.targets"),"fixture manifest");
    File.WriteAllText(Path.Combine(sealedFixture,"RecoveryJournal.cs"),"fixture source");
    Check(!(await tools.ExecuteAsync("alter core",Call("write_file",new {path=Path.Combine(sealedFixture,"RecoveryJournal.cs"),content="destroy",overwrite=true}),default)).Success&&File.ReadAllText(Path.Combine(sealedFixture,"RecoveryJournal.cs"))=="fixture source","standalone runtime rejects sealed core outside protected working directory");
    Check(!(await tools.ExecuteAsync("alter manifest",Call("write_file",new {path=Path.Combine(sealedFixture,"Frozen.targets"),content="bypass",overwrite=true}),default)).Success,"file tool cannot erase sealed module manifest to bypass protection");
    Check(!(await tools.ExecuteAsync("inject source",Call("write_file",new {path=Path.Combine(sealedFixture,"Injected.cs"),content="bypass",overwrite=false}),default)).Success&&!File.Exists(Path.Combine(sealedFixture,"Injected.cs")),"file tool cannot inject new source into externally located sealed module");
    await tools.ExecuteAsync("fixture external",Call("set_control_value",new {element="fixture",value="text"}),default);
    var report = await journal.RestoreAllAsync("FixturePassword!",default);
    Check(report.Restored == 2 && !File.Exists(Path.Combine(tools.Workspace,"tracked.txt")) && report.Remaining.Length == 1, "tool integration reverses edits and creation, reports UIA side effects");
}

await using (var app = Aurora.Gateway.Program.Build(new(Path.Combine(root,"gateway"),TokenLedger.Secret(),null,new("https://provider.invalid/"))))
{
    app.Urls.Add("http://127.0.0.1:0"); await app.StartAsync();
    using var http = new HttpClient(new SocketsHttpHandler {AllowAutoRedirect=false,UseCookies=false}) {BaseAddress=new(app.Urls.Single())};
    var ledger = app.Services.GetRequiredService<TokenLedger>(); var accounts = app.Services.GetRequiredService<AccountStore>();
    var quota = ledger.Issue(new("recovery fixture",10000,90,["light","pro"])); var otherQuota = ledger.Issue(new("other fixture",10000,90,["light","pro"]));
    const string password = "AccountFixture!234", otherPassword = "DifferentFixture!234";
    var account = accounts.Create(new("recovery_user",password,quota.Info.Id)); accounts.Create(new("other_user",otherPassword,otherQuota.Info.Id));
    var login = await AccountProtocol.LoginAsync(http,http.BaseAddress!,new("recovery_user",password),default);
    var beforeInfo = ledger.Inspect(quota.Token);
    await RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,login.AccessToken,password,default); Check(true,"real HTTP current-session/current-password verification returns no credential");
    for (var i=0;i<5;i++) await RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,login.AccessToken,password,default);
    var observedInfo = ledger.Inspect(accounts.Resolve(login.AccessToken));
    Check(observedInfo.Id == beforeInfo.Id && observedInfo.UsedTokens == beforeInfo.UsedTokens && observedInfo.ReservedTokens == beforeInfo.ReservedTokens && observedInfo.TokenLimit == beforeInfo.TokenLimit,
        "repeated verification preserves current session and quota usage");
    await Reject(() => RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,login.AccessToken,otherPassword,default), "another account password cannot authorize current account recovery");
    await Reject(() => RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,quota.Token,password,default), "legacy maintenance token cannot bypass account password verification");
    using var origin = new HttpRequestMessage(HttpMethod.Post,"v1/recovery/verify-password") {Content=JsonContent.Create(new RecoveryPasswordRequest(password))}; origin.Headers.Authorization=new("Bearer",login.AccessToken);origin.Headers.Add("Origin","https://evil.invalid");
    Check((await http.SendAsync(origin)).StatusCode == HttpStatusCode.Forbidden,"cross-site recovery verification rejected");
    using var host = new HttpRequestMessage(HttpMethod.Post,"v1/recovery/verify-password") {Content=JsonContent.Create(new RecoveryPasswordRequest(password))};host.Headers.Authorization=new("Bearer",login.AccessToken);host.Headers.Host="evil.invalid";
    Check((await http.SendAsync(host)).StatusCode == HttpStatusCode.Forbidden,"DNS rebinding cannot use recovery password endpoint");
    var accountFile = Path.Combine(root,"gateway","accounts.json");using var doc=JsonDocument.Parse(File.ReadAllBytes(accountFile));
    Check(doc.RootElement.GetProperty("accounts")[0].GetProperty("sessions").GetArrayLength() == 1 && !File.ReadAllText(accountFile).Contains(password), "password recheck adds no sessions and never saves plaintext");
    accounts.Update(account.Id,new(Password:"ChangedFixture!234"));
    await Reject(() => RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,login.AccessToken,password,default), "password reset invalidates old recovery credential");
    var fresh = accounts.Login(new("recovery_user","ChangedFixture!234"),"fresh-fixture"); accounts.Update(account.Id,new(Enabled:false));
    await Reject(() => RecoveryPasswordProtocol.VerifyAsync(http,http.BaseAddress!,fresh.AccessToken,"ChangedFixture!234",default), "disabled account cannot authorize recovery");
    accounts.Update(account.Id,new(Enabled:true));var unlocked=accounts.Login(new("recovery_user","ChangedFixture!234"),"unlock-fixture");
    for(var i=0;i<5;i++) await Reject(()=>Task.Run(()=>accounts.VerifyRecoveryPassword(unlocked.AccessToken,"WrongFixture!234","recovery-lock-fixture")),"recovery wrong password attempt " + (i+1));
    await Reject(()=>Task.Run(()=>accounts.VerifyRecoveryPassword(unlocked.AccessToken,"ChangedFixture!234","recovery-lock-fixture")),"recovery password attempts reuse account lockout");
    await app.StopAsync();
}
await AccountChecks.RunAsync(root, Check);
File.WriteAllText(Path.Combine(root,"checks.json"),JsonSerializer.Serialize(new {passed=true,count=checks.Count,checks})); Console.WriteLine($"PASS {checks.Count} recovery and account checks");

sealed class Codec : IRecoveryCodec
{
    public bool FailProtect {get;set;}
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    public byte[] Protect(byte[] bytes) { if(FailProtect)throw new IOException("fixture backup unavailable");var result = new byte[28+bytes.Length]; RandomNumberGenerator.Fill(result.AsSpan(0,12)); using var aes=new AesGcm(_key,16);aes.Encrypt(result.AsSpan(0,12),bytes,result.AsSpan(28),result.AsSpan(12,16));return result; }
    public byte[] Unprotect(byte[] bytes) { try { var result=new byte[bytes.Length-28];using var aes=new AesGcm(_key,16);aes.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),result);return result; } catch(CryptographicException e){throw new InvalidDataException("invalid ciphertext",e);} }
}
sealed class DesktopFixture : IDesktopToolAdapter
{ public Task<string> ExecuteAsync(string tool,JsonElement arguments,CancellationToken cancellation)=>Task.FromResult("fixture applied"); }
sealed class FaultTarget : IRecoveryTarget
{
    public byte[] Value=[1];public bool Fail=true;
    public byte[]? Read(string target)=>Value.ToArray();
    public void Restore(string target,byte[]? snapshot){if(Fail)throw new IOException("fixture offline");Value=snapshot!.ToArray();}
}
