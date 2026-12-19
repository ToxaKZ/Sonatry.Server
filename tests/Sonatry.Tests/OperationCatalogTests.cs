using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class OperationCatalogTests
{
    [Fact]
    public async Task EmbeddedHostUsesOnlySelectedPluginRegistrationsWithoutAServer()
    {
        using var directory = new TemporaryDirectory();
        var plugin = new OperationTestPlugin();
        var configuration = new HostConfiguration(1,
            new() { ["sample"] = new("operation-test", true, new()) }, new() { ["local"] = new() });
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "config.json"), new([plugin]));
        var definition = Assert.Single(runtime.Operations.List(["read"]));
        var result = await runtime.Operations.InvokeAsync(definition.Id, new(Input("{\"text\":\"embedded\"}")), new(["read"], false, runtime.Services));
        Assert.Equal("embedded", result.GetString());
    }

    private static JsonElement Input(string text) => JsonDocument.Parse(text).RootElement.Clone();
    private static JsonOperation<OperationTestInput, string> Echo(string id = "test.echo", bool confirmed = false)
        => new(id, "Повторить текст", "Тестовая операция", "test", ["control"],
            (input, _, token) => { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(input.Text + input.Count); }, requiresConfirmation: confirmed);

    [Fact]
    public async Task TypedSchemasAndDefaultsDescribeTheSameHandlerUsedByEmbeddedCallers()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var catalog = new OperationCatalog([Echo("module.With_Underscore.echo")]);
        Assert.Empty(catalog.List(["read"]));
        var description = Assert.Single(catalog.List(["read", "control"]));
        Assert.Equal("text", description.InputSchema.GetProperty("required")[0].GetString());
        Assert.Equal(1, description.InputSchema.GetProperty("properties").GetProperty("count").GetProperty("default").GetInt32());
        Assert.Contains(description.OutputSchema.GetProperty("type").EnumerateArray(), type => type.GetString() == "string");
        var result = await catalog.InvokeAsync(description.Id, new(Input("{\"text\":\"hello\"}")), new(["control"], false, services));
        Assert.Equal("hello1", result.GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"text\":null}")]
    [InlineData("{\"text\":\"a\",\"count\":\"wrong\"}")]
    [InlineData("{\"text\":\"a\",\"count\":\"2\"}")]
    [InlineData("{\"text\":\"a\",\"extra\":true}")]
    public async Task MalformedInputCannotSilentlyChangeMeaning(string json)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var catalog = new OperationCatalog([Echo()]);
        await Assert.ThrowsAsync<JsonException>(async () => await catalog.InvokeAsync("test.echo", new(Input(json)), new(["control"], false, services)));
    }

    [Fact]
    public async Task PermissionsConfirmationAndCancellationAreCheckedBeforeInvokingAPlugin()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var catalog = new OperationCatalog([Echo(confirmed: true)]);
        var input = Input("{\"text\":\"a\"}");
        var denied = await Assert.ThrowsAsync<SonatryException>(async () => await catalog.InvokeAsync("test.echo", new(input, true), new(["read"], true, services)));
        Assert.Equal("forbidden", denied.Code);
        var unconfirmed = await Assert.ThrowsAsync<SonatryException>(async () => await catalog.InvokeAsync("test.echo", new(input), new(["control"], true, services)));
        Assert.Equal("confirmation_required", unconfirmed.Code);
        Assert.Equal("a1", (await catalog.InvokeAsync("test.echo", new(input, true), new(["control"], false, services))).GetString());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await catalog.InvokeAsync("test.echo", new(input, true), new(["control"], false, services), new(canceled: true)));
    }

    [Fact]
    public async Task DuplicateNamesAndOversizedResultsFailExplicitly()
    {
        Assert.Equal("duplicate_operation", Assert.Throws<SonatryException>(() => new OperationCatalog([Echo(), Echo()])).Code);
        Assert.Equal("invalid_operation", Assert.Throws<SonatryException>(() => new OperationCatalog([Echo("../../bad")])).Code);
        using var services = new ServiceCollection().BuildServiceProvider();
        var operation = new JsonOperation<OperationTestInput, string>("test.large", "Large", "Large", "test", ["read"],
            (_, _, _) => ValueTask.FromResult(new string('a', OperationCatalog.MaximumJsonBytes)));
        var error = await Assert.ThrowsAsync<SonatryException>(async () => await new OperationCatalog([operation]).InvokeAsync("test.large",
            new(Input("{\"text\":\"a\"}")), new(["read"], false, services)));
        Assert.Equal("response_limit", error.Code);
    }
}
