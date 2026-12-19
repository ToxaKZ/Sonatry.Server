using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sonatry.Configuration;

namespace Sonatry.Tui;

public static class TuiOperationForm
{
    public static IReadOnlyList<TuiField> Fields(OperationDefinition operation, Guid? sessionId = null, Guid? segmentId = null)
    {
        var schema = Resolve(operation.InputSchema, operation.InputSchema);
        if (Type(schema) != "object")
            return [new("$json", "Входные данные JSON", Default(schema), Secret: operation.SensitiveInput, Multiline: !operation.SensitiveInput)];
        if (!schema.TryGetProperty("properties", out var properties)) return [];
        var required = Required(schema);
        return properties.EnumerateObject().Select(property =>
        {
            var field = Resolve(property.Value, operation.InputSchema);
            var kind = Type(field);
            var optional = !required.Contains(property.Name);
            var title = String(field, "title") ?? property.Name;
            var value = Default(field);
            if (value.Length == 0 && property.Name == "sessionId" && sessionId is not null) value = sessionId.Value.ToString();
            if (value.Length == 0 && property.Name == "segmentId" && segmentId is not null) value = segmentId.Value.ToString();
            if (value.Length == 0 && property.Name == "idempotencyKey") value = Guid.NewGuid().ToString("N");
            if (value.Length == 0 && !optional && kind == "object") value = "{}";
            if (value.Length == 0 && !optional && kind == "array") value = "[]";
            IReadOnlyList<string>? choices = field.TryGetProperty("enum", out var values)
                ? values.EnumerateArray().Select(Text).ToArray() : kind == "boolean" ? ["false", "true"] : null;
            if (optional && choices is not null && !choices.Contains("")) choices = ["", ..choices];
            var secret = operation.SensitiveInput || String(field, "format") == "password";
            if (secret) choices = null;
            var help = String(field, "description");
            if (kind is "object" or "array") help = string.Join(' ', new[] { help, "Введите JSON." }.Where(text => text is not null));
            var parameter = new PluginParameter(property.Name, title, value, "string", Help: help, Choices: choices);
            return new TuiField(property.Name, title + (optional ? "" : " *"), value, choices,
                Secret: secret, Multiline: !secret && (kind is "object" or "array"), Parameter: parameter);
        }).ToArray();
    }

    public static JsonElement ReadInput(OperationDefinition operation, IReadOnlyDictionary<string, string> values)
    {
        var schema = Resolve(operation.InputSchema, operation.InputSchema);
        if (values.TryGetValue("$json", out var raw))
        {
            using var document = JsonDocument.Parse(raw);
            return document.RootElement.Clone();
        }
        var result = new JsonObject();
        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
        {
            var required = Required(schema);
            foreach (var property in properties.EnumerateObject())
            {
                if (!values.TryGetValue(property.Name, out var value) || value.Length == 0 && !required.Contains(property.Name)) continue;
                var field = Resolve(property.Value, operation.InputSchema);
                if ((value.Length == 0 || (Type(field) != "string" && value.Trim() == "null")) && AllowsNull(property.Value, operation.InputSchema))
                { result[property.Name] = null; continue; }
                result[property.Name] = ReadValue(field, value, property.Name);
            }
        }
        return JsonSerializer.SerializeToElement(result);
    }

    private static JsonNode? ReadValue(JsonElement schema, string text, string name)
    {
        var kind = Type(schema);
        if (kind == "string") return JsonValue.Create(text);
        if (kind == "integer" && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)) return JsonValue.Create(integer);
        if (kind == "number" && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)) return JsonValue.Create(number);
        if (kind == "boolean" && bool.TryParse(text, out var boolean)) return JsonValue.Create(boolean);
        if (kind is "object" or "array" or "")
        {
            var node = JsonNode.Parse(text);
            if ((kind == "object" && node is not JsonObject) || (kind == "array" && node is not JsonArray))
                throw new SonatryException("invalid_operation_input", "Поле «" + name + "» должно содержать JSON " + kind + ".");
            return node;
        }
        throw new SonatryException("invalid_operation_input", "Проверьте значение поля «" + name + "»: ожидается " + kind + ".");
    }

    private static HashSet<string> Required(JsonElement schema)
        => schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("required", out var required)
            ? required.EnumerateArray().Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal) : [];

    private static string? String(JsonElement value, string key)
        => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;

    private static string Type(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object) return "";
        if (!schema.TryGetProperty("type", out var type)) return schema.TryGetProperty("properties", out _) ? "object" : "";
        return type.ValueKind == JsonValueKind.String ? type.GetString()! :
            type.EnumerateArray().Select(item => item.GetString()).FirstOrDefault(value => value != "null") ?? "null";
    }

    private static bool AllowsNull(JsonElement schema, JsonElement root)
    {
        if (schema.ValueKind != JsonValueKind.Object) return schema.ValueKind == JsonValueKind.True;
        if (schema.TryGetProperty("anyOf", out var options) && options.EnumerateArray().Any(value => Type(value) == "null")) return true;
        schema = Resolve(schema, root);
        if (schema.ValueKind != JsonValueKind.Object) return schema.ValueKind == JsonValueKind.True;
        return schema.TryGetProperty("type", out var type) &&
            (type.ValueKind == JsonValueKind.String ? type.GetString() == "null" : type.EnumerateArray().Any(value => value.GetString() == "null"));
    }

    private static string Default(JsonElement schema) => schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("default", out var value) ? Text(value) : "";
    private static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.ValueKind == JsonValueKind.Null ? "" : value.GetRawText();

    private static JsonElement Resolve(JsonElement schema, JsonElement root)
    {
        for (var depth = 0; depth < 20; depth++)
        {
            if (schema.ValueKind != JsonValueKind.Object) break;
            if (String(schema, "$ref") is { } reference && reference.StartsWith("#/", StringComparison.Ordinal))
            {
                var resolved = root;
                var found = true;
                foreach (var part in reference[2..].Split('/'))
                    if (!resolved.TryGetProperty(part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal), out resolved)) { found = false; break; }
                if (!found) break;
                schema = resolved;
                continue;
            }
            if (schema.TryGetProperty("anyOf", out var options))
            {
                var option = options.EnumerateArray().FirstOrDefault(value => Type(value) != "null");
                if (option.ValueKind != JsonValueKind.Undefined) { schema = option; continue; }
            }
            break;
        }
        return schema;
    }
}
