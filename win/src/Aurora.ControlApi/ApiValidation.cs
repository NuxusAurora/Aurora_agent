using System.Text.Json;

namespace Aurora.ControlApi;

public static class ApiValidation
{
    public static void NoDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in value.EnumerateObject())
            {
                if (!seen.Add(field.Name)) throw new ApiException("invalid_input", "JSON 字段重复。");
                NoDuplicates(field.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) NoDuplicates(item);
    }
    public static void Validate(JsonElement value, JsonElement schema)
    {
        if (schema.TryGetProperty("type", out var type))
        {
            bool Matches(string? name) => name switch
            {
                "object" => value.ValueKind == JsonValueKind.Object, "array" => value.ValueKind == JsonValueKind.Array,
                "string" => value.ValueKind == JsonValueKind.String, "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "null" => value.ValueKind == JsonValueKind.Null,
                "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                "number" => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number),
                _ => false
            };
            if (!(type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Any(t => Matches(t.GetString())) : Matches(type.GetString())))
                throw new ApiException("invalid_input", "参数类型无效。");
        }
        if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(choice => JsonElement.DeepEquals(value, choice)))
            throw new ApiException("invalid_input", "参数不在允许的选项中。");
        if (value.ValueKind == JsonValueKind.Null) return;
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (text.Contains('\0') || schema.TryGetProperty("maxLength", out var max) && text.Length > max.GetInt32() ||
                schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32())
                throw new ApiException("invalid_input", "文字参数长度无效。");
        }
        if (value.ValueKind == JsonValueKind.Number)
        {
            var number = value.GetDouble();
            if (!double.IsFinite(number) ||
                schema.TryGetProperty("minimum", out var min) && number < min.GetDouble() ||
                schema.TryGetProperty("maximum", out var max) && number > max.GetDouble() ||
                schema.TryGetProperty("exclusiveMinimum", out var exclusive) && number <= exclusive.GetDouble())
                throw new ApiException("invalid_input", "数字参数超出范围。");
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required))
                foreach (var field in required.EnumerateArray())
                    if (!value.TryGetProperty(field.GetString()!, out _)) throw new ApiException("invalid_input", "缺少必需参数。");
            var properties = schema.TryGetProperty("properties", out var p) ? p : default;
            foreach (var field in value.EnumerateObject())
            {
                if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(field.Name, out var child)) Validate(field.Value, child);
                else if (schema.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.False)
                    throw new ApiException("invalid_input", "包含未知参数。");
            }
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("maxItems", out var max) && value.GetArrayLength() > max.GetInt32())
                throw new ApiException("invalid_input", "数组参数过长。");
            if (schema.TryGetProperty("items", out var items)) foreach (var item in value.EnumerateArray()) Validate(item, items);
        }
    }
    internal static string Canonical(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) Write(value, writer);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.ToArray()));
    }
    private static void Write(JsonElement value, Utf8JsonWriter writer)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
            { writer.WritePropertyName(property.Name); Write(property.Value, writer); }
            writer.WriteEndObject();
        }
        else if (value.ValueKind == JsonValueKind.Array)
        { writer.WriteStartArray(); foreach (var item in value.EnumerateArray()) Write(item, writer); writer.WriteEndArray(); }
        else value.WriteTo(writer);
    }
}
