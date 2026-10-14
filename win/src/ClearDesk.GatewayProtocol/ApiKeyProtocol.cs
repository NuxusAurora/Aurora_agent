namespace ClearDesk.GatewayProtocol;

public sealed record CreateApiKeyRequest(string Name);
public sealed record ApiKeyInfo(string Id, string Name, string MaskedKey, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, DateTimeOffset? LastUsedAt, bool Revoked);
public sealed record IssuedApiKey(string Key, ApiKeyInfo Info)
{
    public override string ToString() => "Aurora API key（凭据已隐藏）";
}
public static class ApiKeyProtocol
{
    public const string Prefix = "aurora_key_";
    public static bool IsKey(string value) => value is not null && value.StartsWith(Prefix, StringComparison.Ordinal) &&
        value.Length == Prefix.Length + 43 && value[Prefix.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
