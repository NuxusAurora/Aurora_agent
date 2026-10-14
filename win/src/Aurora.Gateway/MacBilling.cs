using System.Net;
using System.Security.Cryptography;
using System.Text;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed record MacReserveRequest(string OperationId, string Variant, long Maximum);
public sealed record MacSettleRequest(string OperationId, long? Usage, UsageDetails Details);
public sealed record MacSettlement(string OperationId, string Status, long ChargedTokens);

public sealed partial class TokenLedger
{
    private sealed record ForeignOperation(Reservation Reservation, string Variant, DateTimeOffset ExpiresAt,
        string Status = "pending", long? ChargedTokens = null);
    private static bool ValidForeign(Entry entry) => entry.ForeignOperations is null || entry.ForeignOperations.All(o =>
        o is not null && o.Reservation is not null && o.Reservation.TokenId == entry.Id && Guid.TryParseExact(o.Reservation.Id, "N", out _) &&
        o.Reservation.Amount > 0 && o.ExpiresAt > DateTimeOffset.UnixEpoch && o.Variant is "light" or "pro" &&
        (o.Status == "pending" ? o.ChargedTokens is null && entry.Reservations.TryGetValue(o.Reservation.Id, out var amount) && amount == o.Reservation.Amount :
         o.Status is "settled" or "interrupted" && o.ChargedTokens >= 0 && !entry.Reservations.ContainsKey(o.Reservation.Id))) &&
        entry.ForeignOperations.Select(o => o.Reservation.Id).Distinct().Count() == entry.ForeignOperations.Length;
    public Reservation ReserveMac(LedgerAccess access, MacReserveRequest request)
    {
        if (!Guid.TryParseExact(request.OperationId, "N", out _) || request.Maximum is <= 0 or > 1_000_000_000_000 || request.Variant is not ("light" or "pro"))
            throw new GatewayFailure(400, "invalid_mac_reservation", "共享额度请求无效。");
        lock (_gate)
        {
            SweepMac();
            var existing = _entries.SelectMany(e => e.ForeignOperations ?? []).SingleOrDefault(o => o.Reservation.Id == request.OperationId);
            if (existing is not null)
            {
                _ = FindId(access.Id);
                if (existing.Reservation.TokenId != access.Id || existing.Variant != request.Variant || existing.Status != "pending")
                    throw new GatewayFailure(409, "operation_conflict", "共享操作已结束或身份不匹配。");
                return existing.Reservation;
            }
            if (_entries.Sum(e => e.ForeignOperations?.Length ?? 0) >= 1000)
                throw new GatewayFailure(503, "billing_capacity", "共享结算记录暂满，请稍后重试。");
            return Reserve(access, request.Variant, request.Maximum, true, request.OperationId);
        }
    }
    public MacSettlement SettleMac(MacSettleRequest request)
    {
        if (!Guid.TryParseExact(request.OperationId, "N", out _) || request.Usage is < 0 or > 1_000_000_000_000 ||
            request.Details is not { Variant: "light" or "pro", Model.Length: > 0 and <= 200, Outcome.Length: > 0 and <= 100 } ||
            request.Details.InputTokens is < 0 || request.Details.OutputTokens is < 0)
            throw new GatewayFailure(400, "invalid_mac_settlement", "共享结算请求无效。");
        lock (_gate)
        {
            SweepMac();
            var index = Array.FindIndex(_entries, e => e.ForeignOperations?.Any(o => o.Reservation.Id == request.OperationId) == true);
            if (index < 0) throw new GatewayFailure(404, "operation_missing", "共享结算记录不存在。");
            var entry = _entries[index]; var operation = entry.ForeignOperations!.Single(o => o.Reservation.Id == request.OperationId);
            if (operation.Variant != request.Details.Variant) throw new GatewayFailure(409, "operation_conflict", "结算档位不匹配。");
            var charged = request.Usage ?? operation.Reservation.Amount;
            if (operation.Status != "pending")
            {
                if (operation.Status == "settled" && operation.ChargedTokens != charged) throw new GatewayFailure(409, "operation_conflict", "操作已按另一用量结算。");
                return new(request.OperationId, operation.Status, operation.ChargedTokens!.Value);
            }
            var reservations = new Dictionary<string, long>(entry.Reservations); reservations.Remove(request.OperationId);
            var next = _entries.ToArray(); next[index] = entry with
            {
                Reservations = reservations, UsedTokens = checked(entry.UsedTokens + charged),
                ForeignOperations = entry.ForeignOperations!.Select(o => o == operation ? o with { Status = "settled", ChargedTokens = charged } : o).ToArray(),
                Usage = [.. entry.Usage ?? [], new(request.OperationId, _clock.GetUtcNow(), entry.Id, request.Details.Variant,
                    request.Details.Model, request.Details.Outcome, request.Details.InputTokens, request.Details.OutputTokens,
                    charged, request.Usage is null, operation.Reservation.CredentialKind, operation.Reservation.ApiKeyId, operation.Reservation.ApiKeyName)]
            };
            Commit(next); return new(request.OperationId, "settled", charged);
        }
    }
    public void SweepMac()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow(); var changed = false;
            var next = _entries.Select(entry =>
            {
                if (entry.ForeignOperations is null) return entry;
                var reservations = new Dictionary<string, long>(entry.Reservations); var used = entry.UsedTokens;
                var events = new List<UsageEvent>(entry.Usage ?? []); var operations = new List<ForeignOperation>();
                foreach (var operation in entry.ForeignOperations)
                {
                    var current = operation;
                    if (current.Status == "pending" && current.ExpiresAt <= now)
                    {
                        reservations.Remove(current.Reservation.Id); used = checked(used + current.Reservation.Amount);
                        events.Add(new(current.Reservation.Id, now, entry.Id, current.Variant, "unknown", "mac_interrupted", null, null,
                            current.Reservation.Amount, true, current.Reservation.CredentialKind, current.Reservation.ApiKeyId, current.Reservation.ApiKeyName));
                        current = current with { Status = "interrupted", ChargedTokens = current.Reservation.Amount }; changed = true;
                    }
                    if (current.Status != "pending" && current.ExpiresAt.AddHours(1) <= now) { changed = true; continue; }
                    operations.Add(current);
                }
                return entry with { Reservations = reservations, UsedTokens = used, Usage = events.ToArray(), ForeignOperations = operations.ToArray() };
            }).ToArray();
            if (changed) Commit(next);
        }
    }
}

public sealed class MacBillingService(TokenLedger ledger) : BackgroundService
{
    private readonly string _key = Environment.GetEnvironmentVariable("AURORA_MAC_FEDERATION_KEY") ?? "";
    public Task Authorize(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/internal/mac")) return next(context);
        if (_key.Length < 43 || context.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip) ||
            !context.Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
                !(IPAddress.TryParse(context.Request.Host.Host, out var host) && IPAddress.IsLoopback(host)) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(_key)),
                SHA256.HashData(Encoding.UTF8.GetBytes(context.Request.Headers["X-Aurora-Federation"].ToString()))))
            throw new GatewayFailure(401, "federation_unauthorized", "共享身份接口未授权。");
        context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 4096;
        return next(context);
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken)) { if (_key.Length >= 43) ledger.SweepMac(); }
    }
    public static void Map(WebApplication app)
    {
        app.Use(app.Services.GetRequiredService<MacBillingService>().Authorize);
        static string Credential(HttpContext context) => AdminAccess.Bearer(context);
        app.MapPost("/internal/mac/resolve", (HttpContext context, GatewayCredentials credentials, TokenLedger ledger) =>
        {
            var access = credentials.Resolve(Credential(context)); ledger.SweepMac();
            return Results.Json(new { quota = ledger.Inspect(access), access.CredentialKind, access.ApiKeyId, access.ApiKeyName }, JsonData.Options);
        });
        app.MapPost("/internal/mac/reserve", (HttpContext context, MacReserveRequest request, GatewayCredentials credentials, TokenLedger ledger) =>
            Results.Json(ledger.ReserveMac(credentials.Resolve(Credential(context)), request), JsonData.Options));
        app.MapPost("/internal/mac/settle", (MacSettleRequest request, TokenLedger ledger) => Results.Json(ledger.SettleMac(request), JsonData.Options));
    }
}
