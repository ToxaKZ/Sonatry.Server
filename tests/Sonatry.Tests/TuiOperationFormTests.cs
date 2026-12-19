using System.Text.Json;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class TuiOperationFormTests
{
    [Fact]
    public void FieldsUseSchemaDefaultsChoicesAndCurrentSession()
    {
        var sessionId = Guid.NewGuid();
        var definition = Definition("""
            {"type":"object","required":["sessionId"],"properties":{
              "sessionId":{"type":"string","format":"uuid"},
              "limit":{"type":"integer","default":50},
              "enabled":{"type":"boolean","default":true},
              "format":{"type":"string","enum":["srt","vtt"]}
            }}
            """);
        var fields = TuiOperationForm.Fields(definition, sessionId).ToDictionary(field => field.Id);

        Assert.Equal(sessionId.ToString(), fields["sessionId"].Value);
        Assert.EndsWith(" *", fields["sessionId"].Label);
        Assert.Equal("50", fields["limit"].Value);
        Assert.Equal("true", fields["enabled"].Value);
        Assert.Equal(["", "srt", "vtt"], fields["format"].Choices);
    }

    [Fact]
    public void InputPreservesJsonTypesAndOmitsBlankOptionalValues()
    {
        var definition = Definition("""
            {"type":"object","required":["text","count","enabled","settings"],"properties":{
              "text":{"type":"string"},"count":{"type":"integer"},"enabled":{"type":"boolean"},
              "settings":{"type":"object"},"tracks":{"type":"array"},"optional":{"type":"string"}
            }}
            """);
        var input = TuiOperationForm.ReadInput(definition, new Dictionary<string, string>
        {
            ["text"] = "Русский текст", ["count"] = "3", ["enabled"] = "false",
            ["settings"] = "{\"model\":\"local\"}", ["tracks"] = "[\"microphone\"]", ["optional"] = ""
        });

        Assert.Equal("Русский текст", input.GetProperty("text").GetString());
        Assert.Equal(3, input.GetProperty("count").GetInt32());
        Assert.False(input.GetProperty("enabled").GetBoolean());
        Assert.Equal("local", input.GetProperty("settings").GetProperty("model").GetString());
        Assert.Equal("microphone", input.GetProperty("tracks")[0].GetString());
        Assert.False(input.TryGetProperty("optional", out _));
    }

    [Theory]
    [InlineData("integer", "3.5")]
    [InlineData("number", "NaN")]
    [InlineData("boolean", "yes")]
    [InlineData("object", "[]")]
    [InlineData("array", "{}")]
    public void InvalidTypedValuesFailBeforeInvocation(string type, string value)
    {
        var definition = Definition("{\"type\":\"object\",\"required\":[\"value\"],\"properties\":{\"value\":{\"type\":\"" + type + "\"}}}");
        Assert.Throws<SonatryException>(() => TuiOperationForm.ReadInput(definition, new Dictionary<string, string> { ["value"] = value }));
    }

    [Fact]
    public void ReferencesAndNullableTypesKeepTheirMeaning()
    {
        var definition = Definition("""
            {"type":"object","required":["value"],"properties":{"value":{"$ref":"#/$defs/nullable"}},
             "$defs":{"nullable":{"type":["integer","null"]}}}
            """);
        var input = TuiOperationForm.ReadInput(definition, new Dictionary<string, string> { ["value"] = "" });
        Assert.Equal(JsonValueKind.Null, input.GetProperty("value").ValueKind);
    }

    [Fact]
    public void SensitiveOperationsNeverCreateVisibleTextEditors()
    {
        var definition = Definition("""
            {"type":"object","properties":{"name":{"type":"string"},"secret":{"type":"object"},"kind":{"type":"string","enum":["a","b"]}}}
            """) with { SensitiveInput = true };
        Assert.All(TuiOperationForm.Fields(definition), field =>
        {
            Assert.True(field.Secret);
            Assert.False(field.Multiline);
            Assert.Null(field.Choices);
        });
    }

    [Fact]
    public void NonObjectSchemasGetALosslessJsonFallback()
    {
        var definition = Definition("{\"type\":\"array\",\"items\":{\"type\":\"string\"}}");
        Assert.Equal("$json", Assert.Single(TuiOperationForm.Fields(definition)).Id);
        var input = TuiOperationForm.ReadInput(definition, new Dictionary<string, string> { ["$json"] = "[\"Русский\"]" });
        Assert.Equal("Русский", input[0].GetString());
    }

    private static OperationDefinition Definition(string schema)
    {
        using var document = JsonDocument.Parse(schema);
        return new("external.operation", 1, "Внешняя операция", "Описание", "plugin",
            document.RootElement.Clone(), JsonSerializer.SerializeToElement(new { type = "object" }), ["read"]);
    }
}
