using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace Aurora.Gateway;

public sealed record ProviderConnection(string Id, string Name, string Upstream, string? Key, string Model,
    string Format, ImmutableArray<string> Efforts, long? ContextWindow = null, long? MaxOutputTokens = null);
public sealed record ProviderRoute(string ConnectionId, string Effort);
public sealed record ProviderSnapshot(ImmutableArray<ProviderConnection> Connections, ProviderRoute Light, ProviderRoute Pro,
    DateTimeOffset? UpdatedAt, long Revision = 0)
{
    public ProviderConnection Connection(string variant) => Connections.Single(c => c.Id == (variant == "pro" ? Pro : Light).ConnectionId);
    [JsonIgnore] public string? Key => Connection("light").Key;
    [JsonIgnore] public string LightModel => Connection("light").Model;
    [JsonIgnore] public string ProModel => Connection("pro").Model;
}
public sealed record ProviderConnectionUpdate(string Id, string Name, string Upstream, string? Key, string Model,
    string Format, string[] Efforts, long? ContextWindow = null, long? MaxOutputTokens = null, bool ClearKey = false);
public sealed record ProviderUpdate(string? Key = null, string LightModel = "deepseek-flash", string ProModel = "deepseek-flash", bool ClearKey = false,
    ProviderConnectionUpdate[]? Connections = null, ProviderRoute? Light = null, ProviderRoute? Pro = null, long? ExpectedRevision = null);
internal sealed record LegacyProviderSnapshot(string? Key, string LightModel, string ProModel, DateTimeOffset? UpdatedAt);

// Owns persisted secrets and routing. Readers receive immutable per-request snapshots.
public sealed class ProviderSettings
{
    public const int MaximumBytes = 65536;
    public static readonly ImmutableArray<string> AllEfforts = ["default", "none", "minimal", "low", "medium", "high", "xhigh", "max"];
    private readonly string _path;
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private ProviderSnapshot _current;
    public ProviderSettings(GatewayOptions options, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(options.DataDirectory);
        _path = Path.Combine(options.DataDirectory, "provider.json");
        if (!File.Exists(_path)) _current = Legacy(options.DeepSeekKey, "deepseek-flash", "deepseek-flash", options.Upstream, null);
        else
        {
            if (new FileInfo(_path).Length > MaximumBytes) throw new InvalidDataException("Provider settings too large.");
            var bytes = File.ReadAllBytes(_path);
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.TryGetProperty("connections", out _))
                _current = JsonSerializer.Deserialize<ProviderSnapshot>(bytes, JsonData.Options) ?? throw new InvalidDataException("Invalid provider settings.");
            else
            {
                var old = JsonSerializer.Deserialize<LegacyProviderSnapshot>(bytes, JsonData.Options) ?? throw new InvalidDataException("Invalid provider settings.");
                // The former gateway always used Flash, even if its legacy model fields differed.
                _current = Legacy(old.Key, "deepseek-flash", "deepseek-flash", options.Upstream, old.UpdatedAt);
            }
        }
        Validate(_current);
    }
    private static ProviderSnapshot Legacy(string? key, string light, string pro, Uri upstream, DateTimeOffset? at) => new(
        [new("legacy-light", "DeepSeek light", upstream.AbsoluteUri, key, light, "deepseek", ["none", "low", "high", "max"]),
         new("legacy-pro", "DeepSeek pro", upstream.AbsoluteUri, key, pro, "deepseek", ["none", "low", "high", "max"])],
        new("legacy-light", "low"), new("legacy-pro", "max"), at);
    public ProviderSnapshot Snapshot() { lock (_gate) return _current; }
    public object Status()
    {
        var value = Snapshot();
        return new
        {
            configured = value.Connection("light").Key is not null && value.Connection("pro").Key is not null,
            light_model = value.LightModel, pro_model = value.ProModel, light_effort = value.Light.Effort, pro_effort = value.Pro.Effort,
            value.Light, value.Pro, value.Revision, updated_at = value.UpdatedAt,
            connections = value.Connections.Select(c => new { c.Id, c.Name, c.Upstream, c.Model, c.Format, c.Efforts,
                c.ContextWindow, c.MaxOutputTokens, configured = c.Key is not null }).ToArray()
        };
    }
    public ProviderConnection Candidate(ProviderConnectionUpdate update)
    {
        lock (_gate) return Candidate(update, _current);
    }
    private static ProviderConnection Candidate(ProviderConnectionUpdate update, ProviderSnapshot current)
    {
        if (update is null) throw new ArgumentException("模型接入无效。");
        if (update.ClearKey && !string.IsNullOrEmpty(update.Key)) throw new ArgumentException("不能同时保存和清除密钥。");
        var upstream = GatewayValidation.Endpoint(update.Upstream).AbsoluteUri;
        var old = current.Connections.FirstOrDefault(c => c.Id == update.Id);
        var key = update.ClearKey ? null : string.IsNullOrEmpty(update.Key) ? old?.Key : update.Key;
        if (old?.Key is not null && upstream != old.Upstream && string.IsNullOrEmpty(update.Key) && !update.ClearKey)
            throw new ArgumentException("更换 API 地址时，请重新输入密钥或清除原密钥。");
        var result = new ProviderConnection(update.Id, update.Name, upstream, key, update.Model, update.Format,
            update.Efforts?.ToImmutableArray() ?? [], update.ContextWindow, update.MaxOutputTokens);
        ValidateConnection(result);
        return result;
    }
    public void Update(ProviderUpdate update)
    {
        lock (_gate)
        {
            if (update.ExpectedRevision is { } revision && revision != _current.Revision)
                throw new GatewayFailure(409, "provider_changed", "配置已被修改，请刷新后重试。");
            ProviderSnapshot next;
            if (update.Connections is { } connections)
            {
                if (connections.Length is < 1 or > 32 || update.Light is null || update.Pro is null)
                    throw new ArgumentException("请配置 1 至 32 个模型接入，并选择两个档位。");
                next = new(connections.Select(c => Candidate(c, _current)).ToImmutableArray(), update.Light, update.Pro, _clock.GetUtcNow());
            }
            else
            {
                if (update.Light is not null || update.Pro is not null || _current.Connections.Any(c => c.Id is not ("legacy-light" or "legacy-pro")))
                    throw new ArgumentException("请提交完整的模型接入与档位配置。");
                if (update.ClearKey && !string.IsNullOrEmpty(update.Key)) throw new ArgumentException("不能同时保存和清除密钥。");
                var key = update.ClearKey ? null : string.IsNullOrEmpty(update.Key) ? _current.Key : update.Key;
                next = Legacy(key, update.LightModel, update.ProModel, new(_current.Connection("light").Upstream), _clock.GetUtcNow());
            }
            next = next with { Revision = checked(_current.Revision + 1) };
            Validate(next);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(next, JsonData.Options);
            if (bytes.Length > MaximumBytes) throw new ArgumentException("模型配置过大。");
            var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    file.Write(bytes); file.Flush(true);
                }
                File.Move(temporary, _path, true); _current = next;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    private static void Validate(ProviderSnapshot value)
    {
        if (value.Connections.IsDefaultOrEmpty || value.Connections.Length > 32 || value.Revision < 0 ||
            value.Connections.Any(c => c is null) ||
            value.Connections.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != value.Connections.Length)
            throw new ArgumentException("模型接入标识无效或重复。");
        foreach (var connection in value.Connections) ValidateConnection(connection);
        foreach (var route in new[] { value.Light, value.Pro })
            if (route is null || !value.Connections.Any(c => c.Id == route.ConnectionId && c.Efforts.Contains(route.Effort)))
                throw new ArgumentException("请选择已接入的模型及其支持的推理等级。");
    }
    private static void ValidateConnection(ProviderConnection c)
    {
        if (c.Id is null || !Regex.IsMatch(c.Id, "^[A-Za-z0-9_-]{1,64}$") || string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 80 || c.Name.Any(char.IsControl))
            throw new ArgumentException("接入名称或标识无效。");
        if (c.Key is not null && (c.Key.Length is < 16 or > 512 || c.Key.Any(ch => ch < 33 || ch > 126)))
            throw new ArgumentException("密钥格式无效。");
        if (c.Model is null || !Regex.IsMatch(c.Model, "^[A-Za-z0-9_./:-]{1,200}$")) throw new ArgumentException("模型名称无效。");
        if (c.Upstream is null || c.Upstream.Length > 2048 || GatewayValidation.Endpoint(c.Upstream).AbsoluteUri != c.Upstream)
            throw new ArgumentException("API 地址无效。");
        if (c.Format is not ("openai" or "compatible" or "deepseek") || c.Efforts.IsDefaultOrEmpty || c.Efforts.Length > AllEfforts.Length ||
            c.Efforts.Distinct().Count() != c.Efforts.Length || c.Efforts.Any(e => !AllEfforts.Contains(e)) ||
            c.Format == "deepseek" && c.Efforts.Any(e => e is not ("default" or "none" or "low" or "high" or "max")))
            throw new ArgumentException("推理等级或请求格式无效。");
        if (c.ContextWindow.HasValue != c.MaxOutputTokens.HasValue ||
            c.ContextWindow is <= 0 || c.MaxOutputTokens is <= 0 || c.MaxOutputTokens > c.ContextWindow)
            throw new ArgumentException("请同时填写有效的上下文与最大输出 Token，输出不可大于上下文。");
    }
}
