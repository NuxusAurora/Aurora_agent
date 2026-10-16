using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

public sealed record Personalization(string? Nickname = null, string Color = "#F0F2F5");

// Presentation preferences keyed by public login name, separate from credentials and task data.
public sealed class PersonalizationPreferences
{
    public static readonly (string Name, string Color)[] Palette =
    [ ("白", "#F0F2F5"), ("蓝", "#3B82F6"), ("绿", "#22C55E"), ("橙", "#F59E0B"),
      ("紫", "#A78BFA"), ("红", "#EF4444"), ("青", "#22D3EE"), ("粉", "#F472B6") ];
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly string _path;
    private Dictionary<string, Personalization> _profiles = new(StringComparer.Ordinal);
    public string Warning { get; private set; } = "";
    public PersonalizationPreferences(string dataRoot)
    {
        _path = Path.Combine(dataRoot, "personalization.json");
        if (!File.Exists(_path)) return;
        try
        {
            if (new FileInfo(_path).Length > 256 * 1024) throw new InvalidDataException();
            var profiles = JsonSerializer.Deserialize<Dictionary<string, Personalization>>(File.ReadAllText(_path), Json) ?? throw new InvalidDataException();
            if (profiles.Count > 1000) throw new InvalidDataException();
            foreach (var (key, value) in profiles) { if (key != Key(key == "@api-key" ? null : key)) throw new InvalidDataException(); Validate(value); }
            _profiles = profiles;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { Warning = "个性化设置无法读取；原文件保留。"; }
    }
    private static string Key(string? login) => login is null ? "@api-key" : AccountProtocol.DisplayName(login).ToLowerInvariant();
    public Personalization For(string? login) => _profiles.GetValueOrDefault(Key(login)) ?? new();
    public string NameFor(string? login) => For(login).Nickname ?? login ?? "用户";
    public void Save(string? login, string? nickname, string color)
    {
        if (Warning.Length > 0) throw new IOException(Warning);
        var key = Key(login); nickname = string.IsNullOrWhiteSpace(nickname) || nickname.Trim() == login ? null : nickname.Trim();
        var value = new Personalization(nickname, color); Validate(value);
        var candidate = new Dictionary<string, Personalization>(_profiles, StringComparer.Ordinal) { [key] = value };
        if (candidate.Count > 1000) throw new InvalidDataException("个性化设置过多。");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!); var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(candidate, Json)); File.Move(temp, _path, true);
            _profiles = candidate;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static void Validate(Personalization? value)
    {
        if (value is null || value.Color is null || !Palette.Any(p => p.Color == value.Color) ||
            value.Nickname is { } name && (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Length > 40 || name.Any(char.IsControl)))
            throw new ArgumentException("昵称需为1–40个字符，颜色请选择基础颜色。");
    }
}
