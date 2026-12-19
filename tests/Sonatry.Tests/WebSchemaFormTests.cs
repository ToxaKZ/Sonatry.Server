using System.Text.Json;
using Sonatry.Web.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class WebSchemaFormTests
{
    [Fact]
    public void FormKeepsBooleansNumbersAndNestedJsonTyped()
    {
        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { enabled = new { type = "boolean", @default = true }, count = new { type = "integer", @default = 4 },
                configuration = new { type = "object" }, choices = new { type = "array" }, optional = new { type = "string" } },
            required = new[] { "enabled", "count", "configuration", "choices" }
        });
        var fields = WebSchemaField.Create(schema).ToDictionary(field => field.Name);
        fields["configuration"].Value = "{\"source\":\"wav\"}";
        fields["choices"].Value = "[\"local\"]";
        Assert.True(fields["enabled"].Read()!.GetValue<bool>());
        Assert.Equal(4, fields["count"].Read()!.GetValue<int>());
        Assert.Equal("wav", fields["configuration"].Read()!["source"]!.GetValue<string>());
        Assert.Equal("local", fields["choices"].Read()![0]!.GetValue<string>());
        Assert.Null(fields["optional"].Read());
    }

    [Fact]
    public void SessionContextInitializesUuidWithoutChangingSchema()
    {
        var id = Guid.NewGuid();
        var schema = JsonSerializer.SerializeToElement(new { type = "object", properties = new { sessionId = new { type = "string", format = "uuid", title = "Сессия" } } });
        var field = Assert.Single(WebSchemaField.Create(schema, JsonSerializer.SerializeToElement(new { sessionId = id })));
        Assert.Equal("Сессия", field.Title);
        Assert.Equal(id.ToString(), field.Read()!.GetValue<string>());
    }

    [Fact]
    public void OptionalNullDefaultsRemainOmittedInsteadOfBecomingTheStringNull()
    {
        using var document = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{\"profileId\":{\"type\":[\"string\",\"null\"],\"default\":null}}}");
        var field = Assert.Single(WebSchemaField.Create(document.RootElement));
        Assert.Equal("", field.Value);
        Assert.Null(field.Read());
    }

    [Theory]
    [InlineData("{\"type\":\"integer\"}")]
    [InlineData("{\"type\":\"string\"}")]
    [InlineData("{\"type\":\"array\",\"items\":{\"type\":\"string\"}}")]
    [InlineData("true")]
    [InlineData("{\"type\":\"object\",\"additionalProperties\":{\"type\":\"string\"}}")]
    public void ArbitraryRootInputsUseFullJsonFallback(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.True(WebSchemaField.NeedsJsonInput(document.RootElement));
        Assert.Empty(WebSchemaField.Create(document.RootElement));
    }

    [Fact]
    public void RepeatedTopLevelTypesResolveLocalSchemaReferences()
    {
        using var document = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{\"first\":{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"}}},\"second\":{\"$ref\":\"#/properties/first\"}}}");
        var fields = WebSchemaField.Create(document.RootElement);
        Assert.False(WebSchemaField.NeedsJsonInput(document.RootElement));
        Assert.Equal("object", fields[1].Kind);
        fields[1].Value = "{\"name\":\"test\"}";
        Assert.Equal("test", fields[1].Read()!["name"]!.GetValue<string>());
    }
}
