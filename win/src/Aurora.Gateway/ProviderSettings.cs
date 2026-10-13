using System.Text.Json;
using System.Text.RegularExpressions;
using ClearDesk.Core;

namespace Aurora.Gateway;

public sealed record ProviderSnapshot(string? Key, string LightModel, string ProModel, DateTimeOffset? UpdatedAt);
public sealed record ProviderUpdate(string? Key, string LightModel, string ProModel, bool ClearKey = false);

// Owns the writable credential store. Readers get immutable per-request snapshots.
public sealed class ProviderSettings
{
    private readonly string _path;
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private ProviderSnapshot _current;
    public ProviderSettings(GatewayOptions options, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(options.DataDirectory);
        _path = Path.Combine(options.DataDirectory, "provider.json");
        if (File.Exists(_path) && new FileInfo(_path).Length > 4096) throw new InvalidDataException("Provider settings too large.");
        _current = File.Exists(_path) ? JsonSerializer.Deserialize<ProviderSnapshot>(File.ReadAllBytes(_path), JsonData.Options)
            ?? throw new InvalidDataException("Invalid provider settings.") : new(options.DeepSeekKey, options.LightModel, options.ProModel, null);
        Validate(_current.Key, _current.LightModel, _current.ProModel);
        // Preserve existing credential files; the user's product routing now fixes both variants to Flash.
        _current = _current with { LightModel = "deepseek-flash", ProModel = "deepseek-flash" };
    }
    public ProviderSnapshot Snapshot() { lock (_gate) return _current; }
    public object Status()
    {
        var value = Snapshot();
        return new { configured = !string.IsNullOrWhiteSpace(value.Key), light_model = "deepseek-flash", pro_model = "deepseek-flash", light_effort = "low", pro_effort = "max", updated_at = value.UpdatedAt };
    }
    public void Update(ProviderUpdate update)
    {
        lock (_gate)
        {
            if (update.ClearKey && !string.IsNullOrEmpty(update.Key)) throw new ArgumentException("不能同时保存和清除密钥。");
            var key = update.ClearKey ? null : string.IsNullOrEmpty(update.Key) ? _current.Key : update.Key;
            Validate(key, update.LightModel, update.ProModel);
            var next = new ProviderSnapshot(key, "deepseek-flash", "deepseek-flash", _clock.GetUtcNow());
            var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    JsonSerializer.Serialize(file, next, JsonData.Options); file.Flush(true);
                }
                File.Move(temporary, _path, true); _current = next;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    private static void Validate(string? key, string light, string pro)
    {
        if (key is not null && !Regex.IsMatch(key, "^[A-Za-z0-9_-]{16,256}$")) throw new ArgumentException("密钥格式无效。");
        if (light is null || pro is null || !Regex.IsMatch(light, "^[A-Za-z0-9_.-]{1,100}$") || !Regex.IsMatch(pro, "^[A-Za-z0-9_.-]{1,100}$"))
            throw new ArgumentException("模型名称无效。");
    }
}
