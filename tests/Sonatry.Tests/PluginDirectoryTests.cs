using Sonatry.Composition;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Notes;
using Xunit;

namespace Sonatry.Tests;

public sealed class PluginDirectoryTests
{
    [Fact]
    public void ANewFolderSuppliesSettingsBeforeTheAssemblyIsLoaded()
    {
        using var directory = new TemporaryDirectory();
        var configPath = Path.Combine(directory.Path, "host.json");
        var settings = new ConfigurationService(configPath, new PluginDirectory(configPath, BuiltInPlugins.Catalog).Read);
        settings.Initialize(BuiltInPlugins.Defaults());
        Assert.DoesNotContain("external-rule", settings.ReadCatalog().Types.Keys);

        var plugin = Manifest("external-rule");
        WriteBundle(directory.Path, "external", plugin);
        Assert.Empty(settings.ReadCatalog().Issues);
        settings.AddPlugin("external", plugin.Definition.Type);
        Assert.False(settings.Load().Plugins["external"].Enabled);
        Assert.Equal("3", settings.Load().Plugins["external"].Settings["minimum"]);
        settings.SetPlugin("external", "minimum", "7");
        var services = new ServiceCollection();
        settings.ReadCatalog().RegisterAll(services, settings.Load(), directory.Path);

        settings.EnablePlugin("external", true);
        var configured = settings.Load();
        var catalog = settings.ReadCatalog();
        catalog.Validate(configured);
        var failed = Assert.Throws<SonatryException>(() => catalog.RegisterAll(new ServiceCollection(), configured, directory.Path));
        Assert.Equal("plugin_load_failed", failed.Code);

        settings.EnablePlugin("external", false);
        Assert.Equal("7", settings.Load().Plugins["external"].Settings["minimum"]);
        settings.ReadCatalog().RegisterAll(new ServiceCollection(), settings.Load(), directory.Path);
    }

    [Fact]
    public void IncompatibleUnsafeAndDuplicateBundlesDoNotHideOtherModules()
    {
        using var directory = new TemporaryDirectory();
        WriteBundle(directory.Path, "valid", Manifest("valid-external"));
        WriteBundle(directory.Path, "future", Manifest("future-external") with { ApiVersion = PluginManifest.CurrentApiVersion + 1 });
        WriteBundle(directory.Path, "outside", Manifest("outside-external") with { EntryAssembly = "../Example.dll" });
        WriteBundle(directory.Path, "built-in-collision", Manifest("wav"));
        WriteBundle(directory.Path, "duplicate-a", Manifest("duplicate-external"));
        WriteBundle(directory.Path, "duplicate-b", Manifest("duplicate-external"));

        var catalog = new PluginDirectory(Path.Combine(directory.Path, "host.json"), BuiltInPlugins.Catalog).Read();
        Assert.Same(BuiltInPlugins.Catalog.Types["wav"], catalog.Types["wav"]);
        Assert.Contains("valid-external", catalog.Types.Keys);
        Assert.DoesNotContain("future-external", catalog.Types.Keys);
        Assert.DoesNotContain("outside-external", catalog.Types.Keys);
        Assert.DoesNotContain("duplicate-external", catalog.Types.Keys);
        Assert.Equal(4, catalog.Issues.Count);
    }

    [Fact]
    public void ExternalProductPluginUsesTheExplicitlySharedNotesContract()
    {
        using var directory = new TemporaryDirectory();
        var entry = typeof(ExternalNotesObserverPlugin).Assembly.Location;
        var manifest = new PluginManifest("1.0.0", PluginManifest.CurrentApiVersion, Path.GetFileName(entry),
            typeof(ExternalNotesObserverPlugin).FullName!, new ExternalNotesObserverPlugin().Definition);
        var folder = Path.Combine(directory.Path, "plugins", "notes-observer");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), JsonSerializer.Serialize(manifest, ConfigurationStore.JsonOptions));
        File.Copy(entry, Path.Combine(folder, Path.GetFileName(entry)));
        var dependencies = Path.ChangeExtension(entry, ".deps.json");
        File.Copy(dependencies, Path.Combine(folder, Path.GetFileName(dependencies)));
        var notes = typeof(IMeetingAnalysisObserver).Assembly;
        File.Copy(notes.Location, Path.Combine(folder, Path.GetFileName(notes.Location)));
        var configuration = new HostConfiguration(1,
            new() { ["observer"] = new(manifest.Definition.Type, true, new()) }, new() { ["local"] = new() });
        var configPath = Path.Combine(directory.Path, "host.json");

        var shared = new PluginDirectory(configPath, installed: null, sharedContracts: [notes]).Read();
        var sharedServices = new ServiceCollection();
        shared.RegisterAll(sharedServices, configuration, directory.Path);
        using var provider = sharedServices.BuildServiceProvider();
        var observer = Assert.Single(provider.GetServices<IMeetingAnalysisObserver>());
        Assert.NotSame(typeof(ExternalNotesObserver).Assembly, observer.GetType().Assembly);
        var artifact = new DerivedArtifact(Guid.NewGuid(), Guid.NewGuid(), "test", "meeting-analysis", 1, "source", [],
            new("test", "test", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { }));
        observer.AnalysisSaved(artifact);
        Assert.Equal(artifact.Id, observer.GetType().GetProperty(nameof(ExternalNotesObserver.LastArtifactId))!.GetValue(observer));
    }

    private static PluginManifest Manifest(string type) => new("1.0.0", PluginManifest.CurrentApiVersion, "Example.dll",
        "Example.Plugin", new(type, "transcript-rule", "External sample", [new("minimum", "Minimum", "3", "integer")]));

    [Fact]
    public void OldApiAndInvalidRolesAreRejectedBeforeLoadingAndDoNotHideValidPackages()
    {
        using var directory = new TemporaryDirectory();
        WriteBundle(directory.Path, "old", Manifest("old") with { ApiVersion = 1 });
        WriteBundle(directory.Path, "old-audio-api", Manifest("old-audio-api") with { ApiVersion = 2 });
        WriteBundle(directory.Path, "invalid-role", Manifest("invalid-role") with { Definition = Manifest("invalid-role").Definition with { Roles = ["unknown"] } });
        WriteBundle(directory.Path, "valid", Manifest("valid"));
        var catalog = new PluginDirectory(Path.Combine(directory.Path, "host.json")).Read();
        Assert.Equal("valid", Assert.Single(catalog.Types).Key);
        Assert.Equal(3, catalog.Issues.Count);
    }

    private static void WriteBundle(string root, string name, PluginManifest manifest)
    {
        var folder = Path.Combine(root, "plugins", name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), JsonSerializer.Serialize(manifest, ConfigurationStore.JsonOptions));
        File.WriteAllText(Path.Combine(folder, "Example.deps.json"), "{}");
        File.WriteAllText(Path.Combine(folder, "Example.dll"), "The test fixture is deliberately not an assembly.");
    }

    [Fact]
    public void DisabledInterfacePackagesAreListedWithoutLoadingTheirAssembly()
    {
        using var directory = new TemporaryDirectory();
        var manifest = Manifest("disabled-server");
        WriteBundle(directory.Path, "disabled-server", manifest with { Definition = manifest.Definition with { Roles = ["server"] } });
        var packages = new PluginDirectory(Path.Combine(directory.Path, "host.json")).Read();
        var interfaces = new InterfacePluginCatalog<Sonatry.Server.IServerInterfacePlugin>([], packages, "server");
        Assert.Equal("disabled-server", Assert.Single(interfaces.Ids));
        Assert.Empty(interfaces.Enabled(new InterfaceSettings()));
        Assert.Equal("plugin_load_failed", Assert.Throws<SonatryException>(() => interfaces.Get("disabled-server")).Code);
    }
}
