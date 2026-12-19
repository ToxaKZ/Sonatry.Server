using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Sonatry.Server;

namespace Sonatry.Mcp.Server;

public static class McpOperationTools
{
    public const string Prefix = "sonatry_operation_";
    public const string TrustedInputMessage = "trusted_input_required: Enter credentials directly in Sonatry CLI, TUI or Web settings. Do not send a provider key through an MCP conversation.";

    public static string Name(string operationId) => Prefix + operationId;

    public static bool Available(OperationDefinition operation, AccessIdentity actor, bool controlEnabled)
        => operation.Permissions.All(permission => actor.Permissions.Contains(permission, StringComparer.Ordinal)) &&
            (controlEnabled || operation.Permissions.Count > 0 && operation.Permissions.All(permission => permission == "read"));

    public static Tool Describe(OperationDefinition operation)
    {
        var properties = new JsonObject();
        if (!operation.SensitiveInput)
        {
            var schema = JsonNode.Parse(operation.InputSchema.GetRawText())!;
            RebaseReferences(schema);
            properties["input"] = schema;
            properties["confirmed"] = new JsonObject
            {
                ["type"] = "boolean", ["default"] = false,
                ["description"] = operation.RequiresConfirmation
                    ? "Set true only after the user confirms this specific action."
                    : "Explicit confirmation when required by the selected action."
            };
        }
        var input = new JsonObject
        {
            ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false
        };
        if (!operation.SensitiveInput) input["required"] = new JsonArray("input");
        return new Tool
        {
            Name = Name(operation.Id), Title = operation.Title,
            Description = operation.SensitiveInput
                ? operation.Description + " " + TrustedInputMessage
                : operation.Description,
            InputSchema = JsonSerializer.SerializeToElement(input),
            Meta = new JsonObject
            {
                ["sonatry"] = new JsonObject
                {
                    ["operationId"] = operation.Id, ["version"] = operation.Version,
                    ["category"] = operation.Category, ["requiresConfirmation"] = operation.RequiresConfirmation,
                    ["longRunning"] = operation.LongRunning, ["revisionField"] = operation.RevisionField,
                    ["outputSchema"] = JsonNode.Parse(operation.OutputSchema.GetRawText())
                }
            },
            Annotations = new ToolAnnotations
            {
                ReadOnlyHint = operation.Permissions.All(permission => permission == "read"),
                DestructiveHint = operation.RequiresConfirmation
            }
        };
    }

    public static OperationInvocation Parse(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("input", out var input) ||
            arguments.Keys.Any(key => key is not ("input" or "confirmed")) || input.ValueKind == JsonValueKind.Undefined)
            throw new McpProtocolException("Provide input and, when needed, a boolean confirmed field.", McpErrorCode.InvalidParams);
        var confirmed = false;
        if (arguments.TryGetValue("confirmed", out var value))
        {
            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new McpProtocolException("confirmed must be a boolean.", McpErrorCode.InvalidParams);
            confirmed = value.GetBoolean();
        }
        return new(input.Clone(), confirmed);
    }

    private static void RebaseReferences(JsonNode node)
    {
        if (node is not JsonObject schema) return;
        foreach (var key in new[] { "$ref", "$dynamicRef" })
            if (schema[key] is JsonValue value && value.TryGetValue<string>(out var reference) &&
                (reference == "#" || reference.StartsWith("#/", StringComparison.Ordinal)))
                schema[key] = "#/properties/input" + reference[1..];
        foreach (var key in new[] { "$defs", "definitions", "properties", "patternProperties", "dependentSchemas" })
            if (schema[key] is JsonObject children)
                foreach (var child in children.Select(property => property.Value).OfType<JsonNode>()) RebaseReferences(child);
        foreach (var key in new[] { "additionalProperties", "unevaluatedProperties", "propertyNames", "contains", "if", "then", "else", "not", "items", "unevaluatedItems", "contentSchema" })
            if (schema[key] is { } child) RebaseReferences(child);
        foreach (var key in new[] { "allOf", "anyOf", "oneOf", "prefixItems" })
            if (schema[key] is JsonArray children)
                foreach (var child in children.OfType<JsonNode>()) RebaseReferences(child);
    }
}
