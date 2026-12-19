using System.Text.Json;
using Sonatry.Configuration;
using Xunit;

namespace Sonatry.Tests;

public sealed class PluginParameterValidationTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    [InlineData("64")]
    public void IntegerBoundsAreInclusive(string value)
        => PluginParameterValidator.Validate(new("threads", "Threads", "4", "integer", Minimum: 1, Maximum: 64), value);

    [Theory]
    [InlineData("0")]
    [InlineData("65")]
    [InlineData("1.5")]
    [InlineData("many")]
    public void IntegerTypeAndRangeAreValidated(string value)
    {
        var error = Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(new("threads", "Threads", "4", "integer", Minimum: 1, Maximum: 64), value));
        Assert.Equal("invalid_plugin_setting", error.Code);
        Assert.Contains("threads", error.Message);
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1,5")]
    public void DecimalValuesMustBeFiniteAndInvariant(string value)
        => Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(new("threshold", "Threshold", "0.5", "decimal"), value));

    [Fact]
    public void ChoicesAreValidatedWithoutProviderSpecificLogic()
    {
        var parameter = new PluginParameter("operation", "Operation", "translation", Choices: ["translation", "context"]);
        PluginParameterValidator.Validate(parameter, "translation");
        PluginParameterValidator.Validate(parameter, "context");
        Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(parameter, "unknown"));
        Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(parameter, "TRANSLATION"));
    }

    [Theory]
    [InlineData("file")]
    [InlineData("directory")]
    public void PathMetadataValidatesAPathWithoutReadingTheFilesystem(string kind)
    {
        var parameter = new PluginParameter("modelPath", "Model", "models/ggml-base.bin", kind);
        PluginParameterValidator.Validate(parameter, "not-downloaded/model with spaces.bin");
        Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(parameter, " "));
        Assert.Throws<SonatryException>(() => PluginParameterValidator.Validate(parameter, "model\0.bin"));
    }

    [Fact]
    public void MetadataKeepsTheExistingNamespaceAndOldJsonDefaults()
    {
        Assert.Equal(typeof(IAudioSource).Assembly, typeof(PluginDefinition).Assembly);
        var parameter = JsonSerializer.Deserialize<PluginParameter>("""{"key":"model","description":"Model","default":"base","kind":"string"}""", ConfigurationStore.JsonOptions)!;
        Assert.Equal("model", parameter.Key);
        Assert.Null(parameter.Help);
        Assert.Null(parameter.Minimum);
        Assert.Null(parameter.Maximum);
        Assert.Null(parameter.Choices);
    }
}
