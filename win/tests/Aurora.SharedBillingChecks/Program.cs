using Aurora.Gateway;
using ClearDesk.GatewayProtocol;

var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root); var clock = new Clock(); var count = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); count++; Console.WriteLine("PASS " + name); }
void Failure(Action action, int status, string name) { try { action(); throw new Exception("Expected failure: " + name); } catch (GatewayFailure e) { Check(e.Status == status, name); } }
string secret; string operation; long used;
using (var ledger = new TokenLedger(root, clock))
{
    secret = ledger.Issue(new("fixture", 10000, 30, ["light", "pro"])).Token; var access = ledger.Resolve(secret);
    operation = Guid.NewGuid().ToString("N"); var reserve = ledger.ReserveMac(access, new(operation, "light", 600));
    Check(ledger.Inspect(secret).ReservedTokens == 600, "Mac reservation appears in common quota");
    Check(ledger.ReserveMac(access, new(operation, "light", 600)) == reserve, "lost reserve reply is idempotent");
    Failure(() => ledger.ReserveRequest(access, "light", 100), 429, "Windows cannot race an active Mac request");
    var other = ledger.Resolve(ledger.Issue(new("other", 10000, 30, ["light", "pro"])).Token);
    Failure(() => ledger.ReserveMac(other, new(operation, "light", 600)), 409, "operation cannot cross accounts");
    Failure(() => ledger.ReserveMac(access, new(operation, "pro", 600)), 409, "operation cannot switch variant");
    var details = new UsageDetails("light", "fixture-model", "success", 20, 17);
    Check(ledger.SettleMac(new(operation, 37, details)).ChargedTokens == 37, "actual Mac usage settles once");
    Check(ledger.SettleMac(new(operation, 37, details)).ChargedTokens == 37 && ledger.Inspect(secret).UsedTokens == 37, "lost settle reply cannot double charge");
    Failure(() => ledger.SettleMac(new(operation, 38, details)), 409, "conflicting settlement is rejected");
    var local = ledger.ReserveRequest(access, "light", 400); ledger.Settle(local, 23);
    Check(ledger.Inspect(secret).UsedTokens == 60, "Windows and Mac usage use one counter");
    var expiring = Guid.NewGuid().ToString("N"); ledger.ReserveMac(access, new(expiring, "pro", 80)); clock.Advance(TimeSpan.FromMinutes(11)); ledger.SweepMac();
    Check(ledger.Inspect(secret).ReservedTokens == 0 && ledger.Inspect(secret).UsedTokens == 140, "Mac crash lease is conservatively settled and releases the account");
    Check(ledger.SettleMac(new(expiring, 1, new("pro", "fixture-model", "late", 1, 0))).Status == "interrupted" && ledger.Inspect(secret).UsedTokens == 140, "late settlement cannot refund a completed lease");
    var revoked = ledger.Issue(new("revocation", 100, 30, ["light"])); var revokedOperation = Guid.NewGuid().ToString("N");
    ledger.ReserveMac(ledger.Resolve(revoked.Token), new(revokedOperation, "light", 40)); ledger.Revoke(revoked.Info.Id);
    Check(ledger.SettleMac(new(revokedOperation, 9, details)).ChargedTokens == 9, "revocation does not prevent settlement of real prior usage");
    var longModel = Guid.NewGuid().ToString("N"); ledger.ReserveMac(access, new(longModel, "light", 10));
    Check(ledger.SettleMac(new(longModel, 1, details with { Model = new string('m', 180) })).ChargedTokens == 1, "valid long provider model identifier cannot prevent actual settlement");
    var interrupted = Guid.NewGuid().ToString("N"); ledger.ReserveMac(access, new(interrupted, "light", 70)); used = ledger.Inspect(secret).UsedTokens;
}
using (var ledger = new TokenLedger(root, clock))
{
    Check(ledger.Inspect(secret).UsedTokens == used + 70 && ledger.Inspect(secret).ReservedTokens == 0, "authority restart resolves unknown Mac reservations once");
    Check(ledger.SettleMac(new(operation, 37, new("light", "fixture-model", "success", 20, 17))).Status == "settled", "durable completed receipt survives restart");
}
using (var ledger = new TokenLedger(root, clock)) Check(ledger.Inspect(secret).UsedTokens == used + 70, "second restart cannot charge the same unknown request again");
var corrupt = Path.Combine(root, "corrupt"); Directory.CreateDirectory(corrupt);
var document = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root, "tokens.json")))!.AsArray();
document[0]!["foreign_operations"]![0]!["status"] = "pending";
File.WriteAllText(Path.Combine(corrupt, "tokens.json"), document.ToJsonString());
try { using var invalid = new TokenLedger(corrupt, clock); throw new Exception("Expected corrupted receipt rejection"); }
catch (InvalidDataException) { Check(true, "corrupted foreign receipt fails closed before serving quota"); }
Console.WriteLine($"{count} shared billing checks passed.");
sealed class Clock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 10, 14, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan value) => _now += value;
}
