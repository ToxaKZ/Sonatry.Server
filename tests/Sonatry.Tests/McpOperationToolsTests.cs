using System.Text.Json;
using ModelContextProtocol;
using Sonatry.Mcp.Server;
using Sonatry.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class McpOperationToolsTests
{
    [Fact]
    public void NamesPreserveDistinctOperationIds()
    {
        Assert.Equal("sonatry_operation_plugin.stats", McpOperationTools.Name("plugin.stats"));
        Assert.NotEqual(McpOperationTools.Name("plugin.stats"), McpOperationTools.Name("plugin-stats"));
    }

    [Fact]
    public void ControlSwitchAndActorPermissionsBothApply()
    {
        var owner = new AccessIdentity("owner", ["read", "control", "configure"]);
        var reader = new AccessIdentity("reader", ["read"]);
        Assert.True(McpOperationTools.Available(Definition(), reader, controlEnabled: false));
        Assert.False(McpOperationTools.Available(Definition() with { Permissions = ["control"] }, owner, controlEnabled: false));
        Assert.False(McpOperationTools.Available(Definition() with { Permissions = ["configure"] }, owner, controlEnabled: false));
        Assert.False(McpOperationTools.Available(Definition() with { Permissions = ["control"] }, reader, controlEnabled: true));
        Assert.True(McpOperationTools.Available(Definition() with { Permissions = ["control", "configure"] }, owner, controlEnabled: true));
    }

    [Fact]
    public void SensitiveOperationsDoNotAskTheModelForCredentialValues()
    {
        var operation = Definition() with
        {
            SensitiveInput = true,
            InputSchema = Json("""{"type":"object","properties":{"apiKey":{"type":"string"}},"required":["apiKey"]}""")
        };
        var tool = McpOperationTools.Describe(operation);
        Assert.Empty(tool.InputSchema.GetProperty("properties").EnumerateObject());
        Assert.DoesNotContain("apiKey", tool.InputSchema.GetRawText());
        Assert.Contains("trusted_input_required", tool.Description);
    }

    [Fact]
    public void WrappedSchemaRebasesReferencesWithoutChangingLiteralData()
    {
        var schema = Json("""
            {
              "type":"object",
              "$defs":{"value":{"type":"string"}},
              "properties":{
                "default":{"$ref":"#/$defs/value"},
                "recursive":{"$ref":"#"},
                "anchored":{"$ref":"#entry"},
                "literal":{"type":"object","default":{"$ref":"#/keep-this-data"}}
              }
            }
            """);
        var operation = Definition() with { InputSchema = schema };
        var tool = McpOperationTools.Describe(operation);
        Assert.Equal("object", tool.Meta!["sonatry"]!["outputSchema"]!["type"]!.GetValue<string>());
        tool.Meta["sonatry"]!["outputSchema"]!["type"] = "string";
        Assert.Equal("object", operation.OutputSchema.GetProperty("type").GetString());
        var input = tool.InputSchema.GetProperty("properties").GetProperty("input");
        var properties = input.GetProperty("properties");
        Assert.Equal("#/properties/input/$defs/value", properties.GetProperty("default").GetProperty("$ref").GetString());
        Assert.Equal("#/properties/input", properties.GetProperty("recursive").GetProperty("$ref").GetString());
        Assert.Equal("#entry", properties.GetProperty("anchored").GetProperty("$ref").GetString());
        Assert.Equal("#/keep-this-data", properties.GetProperty("literal").GetProperty("default").GetProperty("$ref").GetString());
        Assert.Equal("#/$defs/value", schema.GetProperty("properties").GetProperty("default").GetProperty("$ref").GetString());
    }

    [Fact]
    public void InvocationKeepsInputAndExplicitConfirmation()
    {
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"input":{"sessionId":"test"},"confirmed":true}""")!;
        var invocation = McpOperationTools.Parse(arguments);
        Assert.True(invocation.Confirmed);
        Assert.Equal("test", invocation.Input.GetProperty("sessionId").GetString());
        arguments.Remove("confirmed");
        Assert.False(McpOperationTools.Parse(arguments).Confirmed);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"input\":{},\"confirmed\":\"true\"}")]
    [InlineData("{\"input\":{},\"unexpected\":true}")]
    public void MalformedInvocationIsRejectedWithoutEchoingInput(string json)
    {
        var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
        Assert.Throws<McpProtocolException>(() => McpOperationTools.Parse(arguments));
    }

    private static OperationDefinition Definition() => new("plugin.stats", 1, "Statistics", "Read module statistics.", "plugins",
        Json("{\"type\":\"object\",\"properties\":{}}"), Json("{\"type\":\"object\"}"), ["read"]);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();
}
