using System.Text.Json;

namespace ClearDesk.Core;

public static class PlanSchema
{
    public static string Create(string[]? dockItems = null, bool desktopCreation = false)
    {
        var fields = new Dictionary<string, object>
        {
            ["kind"] = new { type = "string", @enum = desktopCreation ? Actions.Kinds : Actions.Kinds.Except(Actions.CreationKinds).ToArray() },
            ["target"] = Nullable("string"), ["count"] = Nullable("integer"),
            ["anchor"] = Nullable("string"), ["reference"] = Nullable("string"),
            ["x"] = Nullable("number"), ["y"] = Nullable("number"),
            ["font_size"] = Nullable("number"), ["color"] = Nullable("string"),
            ["enabled"] = Nullable("boolean"), ["url"] = Nullable("string"), ["app"] = Nullable("string"), ["lrc_path"] = Nullable("string"),
            ["items"] = new { type = new[] { "array", "null" }, items = new { type = "string", @enum = dockItems ?? DockSettings.AllowedItems } }
        };
        if (desktopCreation) fields["document"] = new
        {
            type = new[] { "object", "null" }, additionalProperties = false,
            required = new[] { "title", "html", "width", "height" },
            properties = new
            {
                title = new { type = "string", maxLength = 60 }, html = new { type = "string", maxLength = 24000 },
                width = new { type = "number", minimum = 160, maximum = 800 }, height = new { type = "number", minimum = 100, maximum = 800 }
            }
        };
        if (desktopCreation) fields["avoid_areas"] = new
        {
            type = new[] { "array", "null" }, maxItems = 8,
            items = new { type = "object", additionalProperties = false, required = new[] { "x", "y", "width", "height" },
                properties = new { x = new { type = "number" }, y = new { type = "number" }, width = new { type = "number", exclusiveMinimum = 0 }, height = new { type = "number", exclusiveMinimum = 0 } } }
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
