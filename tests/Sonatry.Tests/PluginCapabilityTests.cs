using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class PluginCapabilityTests
{
    [Fact]
    public void OldMetadataKeepsItsConstructorAndCategoryFallback()
    {
        var metadata = JsonSerializer.Deserialize<PluginDefinition>("""
            {"type":"old-source","category":"audio-source","description":"Legacy module","parameters":[]}
            """, ConfigurationStore.JsonOptions)!;
        Assert.True(metadata.ProvidesCapability("audio-source"));
        Assert.False(metadata.ProvidesCapability("segmenter"));
        Assert.NotNull(typeof(PluginDefinition).GetConstructor([typeof(string), typeof(string), typeof(string), typeof(IReadOnlyList<PluginParameter>)]));
    }

    [Fact]
    public void OnePluginCanBeSelectedAndRequiredForSeveralContracts()
    {
        var plugin = new MultiCapabilityPlugin();
        var catalog = new PluginCatalog([plugin]);
        var configuration = Configuration();
        var context = new PluginContext(configuration, Directory.GetCurrentDirectory(), catalog);
        foreach (var capability in new[] { "audio-source", "segmenter", "recognizer" })
        {
            Assert.Contains(catalog.Types.Values, type => type.Definition.ProvidesCapability(capability));
            context.Require("multi", capability);
        }
        Assert.False(plugin.Definition.ProvidesCapability("processing"));
        Assert.Equal("plugin_dependency_missing", Assert.Throws<SonatryException>(() => context.Require("multi", "archive")).Code);
    }



    [Fact]
    public async Task RegistrationAndReturnedSnapshotsCannotChangeTheActiveConfiguration()
    {
        using var directory = new TemporaryDirectory();
        var configuration = new HostConfiguration(1,
            new() { ["probe"] = new("mutation-probe", true, new() { ["marker"] = "before" }) }, new() { ["local"] = new() });
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "host.json"), new PluginCatalog([new MutationProbePlugin()]));
        Assert.Equal("before", configuration.Plugins["probe"].Settings["marker"]);
        runtime.Configuration.Plugins["probe"].Settings["marker"] = "changed-by-caller";
        Assert.Equal("before", runtime.Configuration.Plugins["probe"].Settings["marker"]);
        Assert.Equal("before", runtime.Services.GetRequiredKeyedService<Func<string>>("probe")());
    }

    private static HostConfiguration Configuration() => new(1,
        new() { ["multi"] = new("multi-stage", true, new()) },
        new() { ["local"] = new(RecognizerId: "multi", SegmenterId: "multi", ChunkSeconds: 1) }, FileSourceId: "multi");
}
