using System.Text.Json;

namespace ClearDesk.Core;

public static class PlanSchema
{
    public static string Create(string[]? dockItems = null)
    {
        var fields = new Dictionary<string, object>
        {
            ["kind"] = new { type = "string", @enum = Actions.Kinds },
            ["target"] = Nullable("string"), ["count"] = Nullable("integer"),
            ["anchor"] = Nullable("string"), ["reference"] = Nullable("string"),
            ["x"] = Nullable("number"), ["y"] = Nullable("number"),
            ["font_size"] = Nullable("number"), ["color"] = Nullable("string"),
            ["enabled"] = Nullable("boolean"), ["url"] = Nullable("string"), ["app"] = Nullable("string"), ["lrc_path"] = Nullable("string"),
            ["items"] = new { type = new[] { "array", "null" }, items = new { type = "string", @enum = dockItems ?? DockSettings.AllowedItems } }
        };
        return JsonSerializer.Serialize(new
        {
            type = "object", additionalProperties = false,
            required = new[] { "reply", "actions" },
            properties = new
            {
                reply = new { type = "string" },
                actions = new { type = "array", items = new { type = "object", additionalProperties = false, required = fields.Keys.ToArray(), properties = fields } }
            }
        });
    }
    private static object Nullable(string type) => new { type = new[] { type, "null" } };
}
