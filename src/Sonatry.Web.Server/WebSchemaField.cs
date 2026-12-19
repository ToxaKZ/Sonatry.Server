using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sonatry.Web.Server;

public sealed class WebSchemaField
{
    public string Name { get; }
    public string Title { get; }
    public string Description { get; }
    public string Kind { get; }
    public string[] Choices { get; }
    public bool Required { get; }
    public string Value { get; set; }
    public bool Checked { get; set; }

    public WebSchemaField(string name, JsonElement schema, bool required, JsonElement? initial, JsonElement? presentation = null)
    {
        Name = name;
        Title = presentation is { } label ? Text(label, "title") ?? Text(schema, "title") ?? name : Text(schema, "title") ?? name;
        Description = presentation is { } help ? Text(help, "description") ?? Text(schema, "description") ?? "" : Text(schema, "description") ?? "";
        Required = required;
        Kind = schema.TryGetProperty("type", out var type) ? type.ValueKind == JsonValueKind.String ? type.GetString()! :
            type.EnumerateArray().FirstOrDefault(item => item.GetString() != "null").GetString() ?? "string" : "object";
        Choices = schema.TryGetProperty("enum", out var choices) ? choices.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToArray() : [];
        var value = initial ?? (presentation is { } displayed && displayed.TryGetProperty("default", out var displayedDefault) ? displayedDefault :
            schema.TryGetProperty("default", out var fallback) ? fallback : (JsonElement?)null);
        Value = value is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } ? "" :
            value is { ValueKind: JsonValueKind.String } ? value.Value.GetString() ?? "" : value.Value.GetRawText();
        Checked = value is { ValueKind: JsonValueKind.True };
    }

    public JsonNode? Read(bool textBoolean = false)
    {
        if (Kind == "boolean")
        {
            if (!textBoolean) return !Required && !Checked && Value.Length == 0 ? null : JsonValue.Create(Checked);
            if (bool.TryParse(Value, out var boolean)) return JsonValue.Create(boolean);
            if (!Required && Value.Length == 0) return null;
            throw new JsonException("Use true or false.");
        }
        if (Value.Length == 0)
        {
            if (Required && Kind == "string") return JsonValue.Create("");
            if (!Required) return null;
        }
        return Kind switch
        {
            "string" => JsonValue.Create(Value),
            "integer" or "number" or "array" or "object" => JsonNode.Parse(Value),
            _ => JsonNode.Parse(Value)
        };
    }

    public static IReadOnlyList<WebSchemaField> Create(JsonElement schema, JsonElement? initial = null)
    {
        var root = schema;
        schema = Resolve(schema, root);
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties)) return [];
        var required = schema.TryGetProperty("required", out var keys)
            ? keys.EnumerateArray().Select(key => key.GetString()).ToHashSet() : [];
        return properties.EnumerateObject().Select(property => new WebSchemaField(property.Name, Resolve(property.Value, root),
            required.Contains(property.Name), initial is { } value && value.TryGetProperty(property.Name, out var input) ? input : null, property.Value)).ToArray();
    }

    public static bool NeedsJsonInput(JsonElement schema)
    {
        schema = Resolve(schema, schema);
        return schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out _);
    }

    public static JsonElement Resolve(JsonElement schema, JsonElement root)
    {
        for (var depth = 0; depth < 12 && schema.ValueKind == JsonValueKind.Object; depth++)
        {
            if (schema.TryGetProperty("$ref", out var reference) && reference.ValueKind == JsonValueKind.String &&
                reference.GetString() is { } path && path.StartsWith("#/", StringComparison.Ordinal))
            {
                var target = root;
                var resolved = true;
                foreach (var part in path[2..].Split('/'))
                {
                    if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(Uri.UnescapeDataString(part).Replace("~1", "/").Replace("~0", "~"), out target)) { resolved = false; break; }
                }
                if (!resolved) return schema;
                schema = target;
                continue;
            }
            if (schema.TryGetProperty("anyOf", out var alternatives) && alternatives.ValueKind == JsonValueKind.Array)
            {
                var choice = alternatives.EnumerateArray().FirstOrDefault(item => !(item.ValueKind == JsonValueKind.Object && item.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "null"));
                if (choice.ValueKind != JsonValueKind.Undefined) { schema = choice; continue; }
            }
            break;
        }
        return schema;
    }

    private static string? Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
