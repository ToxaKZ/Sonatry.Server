using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sonatry.Application;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Server;
using Sonatry.Storage.Sqlite;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class PluginArchitectureV2Tests
{
    private static HostConfiguration Configuration() => new(1,
        new() { ["bundle"] = new("minimal-runtime", true, new()) },
        new() { ["selected"] = new("selected", "bundle.recognizer", SegmenterId: "bundle.segmenter") },
        ActiveProfile: "selected", ArchiveId: "disabled", FileSourceId: "bundle.source");

    [Fact]
    public async Task OwnershipTracksUnrelatedModuleOperationAndPanelIds()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Configuration();
        configuration.Plugins["commands"] = new("operation-test", true, new());
        configuration.Plugins["custom-panel"] = new("test-panel", true, new());
        var catalog = new PluginCatalog([new MinimalRuntimeTestPlugin(), new OperationTestPlugin(), new TestPlugin()]);
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "host.json"), catalog);
        _ = runtime.Operations.List(["read"]);
        var panel = Assert.Single(runtime.Panels.List("session"));
        Assert.True(runtime.Exports.Owns("bundle", "module", "recognizer:bundle.recognizer"));
        Assert.True(runtime.Exports.Owns("commands", "operation", "plugin.commands.echo"));
        Assert.True(runtime.Exports.Owns("custom-panel", "panel", panel.Id));
        Assert.All(runtime.Host.Modules.Where(module => module.Id.StartsWith("bundle.", StringComparison.Ordinal)), module => Assert.Equal("bundle", module.OwnerId));

        var settings = new ConfigurationService(Path.Combine(directory.Path, "settings.json"), catalog);
        settings.Initialize(configuration with { FileSourceId = "unrelated" });
        Assert.Equal("plugin_in_use", Assert.Throws<SonatryException>(() => settings.RemovePlugin("bundle")).Code);
        settings.SetProfile("selected", "recognizerId", "unrelated");
        settings.SetProfile("selected", "segmenterId", "unrelated");
        settings.RemovePlugin("bundle");
        Assert.DoesNotContain("bundle", settings.Load().Plugins.Keys);
    }

    [Fact]
    public async Task ReadOnlySessionContractsExposeTheSameSessionAndEvents()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Configuration();
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "host.json"), new([new MinimalRuntimeTestPlugin()]));
        var reader = runtime.Services.GetRequiredService<ISessionReader>();
        var session = runtime.Sessions.Create(new("Contract session", [new("audio", "bundle.source", "synthetic")], configuration.Profiles["selected"]));
        var view = reader.GetSession(session.Id);
        await using var events = view.Subscribe();
        session.Start();
        await view.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotEmpty(reader.GetTranscript(view.Id).Segments);
        var received = new List<SessionEvent>();
        await foreach (var item in events.ReadAllAsync()) received.Add(item);
        Assert.Contains(received, item => item.Type == "transcript.segment");
        Assert.Equal(typeof(ISessionReader).Assembly, typeof(ISessionObserver).Assembly);
    }

    [Fact]
    public async Task ExplicitGraphOutputsKeepAlternativeRecognitionOutOfThePrimaryTranscript()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Configuration();
        var profile = configuration.Profiles["selected"] with { Pipeline = new([
            new("source", "$source"), new("segmenter", "$segmenter"), new("main", "$recognizer"), new("alternative", "$recognizer")
        ], [new("source", "audio.frame", "segmenter", "audio.frame"), new("segmenter", "speech.segment", "main", "speech.segment"), new("segmenter", "speech.segment", "alternative", "speech.segment")], Outputs: [new("main", "transcript.segment"), new("alternative", "transcript.segment", "alternative")]) };
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "host.json"), new([new MinimalRuntimeTestPlugin()]));
        var session = runtime.Sessions.Create(new("Branches", [new("audio", "bundle.source", "synthetic")], profile));
        await using var events = session.Subscribe();
        session.Start();
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SessionState.Completed, session.Snapshot.State);
        Assert.NotEmpty(session.Transcript);
        var alternative = new List<JsonElement>();
        await foreach (var item in events.ReadAllAsync()) if (item.Type == "pipeline.output" && item.Payload is JsonElement value) alternative.Add(value);
        Assert.Equal(session.Transcript.Count, alternative.Count);
        Assert.All(alternative, output => { Assert.Equal("alternative", output.GetProperty("name").GetString()); Assert.Equal("alternative", output.GetProperty("nodeId").GetString()); });
        var invalid = profile with { Pipeline = profile.Pipeline with { Outputs = [new("missing", "transcript.segment")] } };
        Assert.Equal("invalid_pipeline", Assert.Throws<SonatryException>(() => runtime.Sessions.Create(new("Invalid", [new("audio", "bundle.source", "synthetic")], invalid))).Code);
    }

    [Fact]
    public async Task IndependentArtifactStorageRegistersAndDeletesItsSessionData()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Configuration() with { ArchiveId = "archive", ArtifactStoreId = "results" };
        configuration.Plugins["archive"] = new("sqlite", true, new() { ["databasePath"] = "archive.db" });
        configuration.Plugins["results"] = new("sqlite", true, new() { ["databasePath"] = "results.db" });
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "host.json"), new([new MinimalRuntimeTestPlugin(), new SqlitePlugin()]));
        var session = runtime.Sessions.Start(new("Separate stores", [new("audio", "bundle.source", "synthetic")], configuration.Profiles["selected"]));
        await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotSame(runtime.Services.GetRequiredService<IMeetingArchive>(), runtime.Artifacts);
        runtime.Artifacts.SaveArtifact(new(Guid.NewGuid(), session.Id, "local", "translation", 1, "synthetic", [],
            new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { text = "translated" })));
        Assert.NotNull(runtime.Artifacts.GetLatestArtifact(session.Id, "translation"));
        Assert.NotEmpty(runtime.Archive.Get(session.Id).Segments);
        var backing = runtime.Services.GetRequiredKeyedService<SqliteMeetingArchive>("results");
        Assert.Empty(backing.List());
        await runtime.Archive.DeleteAsync(session.Id);
        Assert.Null(runtime.Artifacts.GetLatestArtifact(session.Id, "translation"));
        Assert.Empty(runtime.Archive.List());
        Assert.DoesNotContain(typeof(IArtifactStore).GetMethods(), method => method.Name is "CommitArtifact" or "ListObligations" or "SaveObligation");
    }

    [Fact]
    public void DeletingOnlyArtifactsKeepsTheAuthoritativeTranscriptAndNotes()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var id = Guid.NewGuid();
        archive.SaveSession(new(id, "Original", SessionState.Completed, new(), [new("audio", "wav", "synthetic.wav")], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, 1, null));
        archive.SaveSegment(new(Guid.NewGuid(), id, "audio", TimeSpan.Zero, TimeSpan.FromSeconds(1), "Original text", "en"));
        archive.SetNotes(id, "User notes");
        archive.SaveArtifact(new(Guid.NewGuid(), id, "local", "translation", 1, "synthetic", [],
            new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { text = "translated" })));
        archive.DeleteSessionArtifacts(id);
        Assert.Equal("Original text", Assert.Single(archive.Get(id).Segments).Text);
        Assert.Equal("User notes", archive.GetNotes(id));
        Assert.Null(archive.GetLatestArtifact(id, "translation"));
    }

    [Fact]
    public async Task LegacyQueriesAreAdaptersOverOneCatalogAndValidateBothEntryPoints()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var legacy = new LegacyQueryFixture();
        var catalog = new OperationCatalog([], [legacy]);
        var queries = new SessionQueryService(catalog, services);
        Assert.Equal("legacy-mcp", Assert.Single(queries.List()).McpTool);
        var result = await queries.ReadAsync("legacy", Guid.NewGuid());
        Assert.Equal(1, result.GetProperty("calls").GetInt32());
        await Assert.ThrowsAsync<ArgumentException>(async () => await catalog.InvokeAsync("query.legacy",
            new(JsonSerializer.SerializeToElement(new { sessionId = Guid.Empty })), new(["read"], false, services)));
        Assert.Equal(1, legacy.Calls);
    }

    [Fact]
    public async Task QueryAliasesInvokeOneOperationAndShareItsResponseLimit()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var calls = 0;
        var handler = new JsonOperation<SessionQueryInput, int>("plugin.test.read", "Read", "Read", "test", ["read"],
            (_, _, _) => ValueTask.FromResult(++calls), aliases: [new("query", "old-query"), new("cli", "old-command"), new("mcp", "old-tool")]);
        var operations = new OperationCatalog([handler]);
        var queries = new SessionQueryService(operations, services);
        var query = Assert.Single(queries.List());
        Assert.Equal("old-command", query.CliCommand);
        Assert.Equal("old-tool", query.McpTool);
        Assert.Equal(1, (await queries.ReadAsync("old-query", Guid.NewGuid())).GetInt32());
        Assert.Equal(2, (await operations.InvokeAsync(handler.Definition.Id,
            new(JsonSerializer.SerializeToElement(new { sessionId = Guid.NewGuid() })), new(["read"], false, services))).GetInt32());
        Assert.Single(operations.List(["read"]));
    }

    [Fact]
    public void LegacyInterfaceSettingsRoundTripWithoutSharingMutableState()
    {
        var legacy = JsonSerializer.Deserialize<InterfaceSettings>("{\"tui\":false,\"cli\":true,\"mcp\":true,\"http\":false,\"web\":true}", ConfigurationStore.JsonOptions)!;
        var current = legacy.SetEnabled("sixth", true);
        Assert.False(legacy.IsEnabled("sixth"));
        Assert.True(current.IsEnabled("sixth"));
        Assert.True(current.Mcp); Assert.True(current.Web); Assert.False(current.Tui);
        var roundTrip = JsonSerializer.Deserialize<InterfaceSettings>(JsonSerializer.Serialize(current, ConfigurationStore.JsonOptions), ConfigurationStore.JsonOptions)!;
        Assert.Equal(current, roundTrip);
        Assert.Equal(current.GetHashCode(), roundTrip.GetHashCode());
    }

    [Fact]
    public async Task ExternalServerAndClientInterfacesLoadFromTheirPackages()
    {
        using var directory = new TemporaryDirectory();
        Bundle(directory.Path, new SixthServerInterfacePlugin());
        Bundle(directory.Path, new SixthClientInterfacePlugin());
        var packages = new PluginDirectory(Path.Combine(directory.Path, "host.json"), null,
            [typeof(IServerInterfacePlugin).Assembly, typeof(IClientInterfacePlugin).Assembly]).Read();
        Assert.Empty(packages.Issues);
        var servers = new InterfacePluginCatalog<IServerInterfacePlugin>([], packages, "server");
        var clients = new InterfacePluginCatalog<IClientInterfacePlugin>([], packages, "client");
        Assert.NotSame(typeof(SixthServerInterfacePlugin).Assembly, servers.Get("sixth").GetType().Assembly);
        Assert.Equal(2, await clients.Get("sixth-client").RunAsync(["one", "two"]));
        Assert.Empty(servers.Enabled(new InterfaceSettings()));
        var settings = new InterfaceSettings().SetEnabled("sixth", true);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var options = new ServerOptions(Path.Combine(directory.Path, "host.json"), "http://127.0.0.1:0", "unused", false);
        foreach (var plugin in servers.Enabled(settings)) plugin.Register(builder.Services, options);
        await using var app = builder.Build();
        app.Urls.Add(options.Url);
        foreach (var plugin in servers.Enabled(settings)) plugin.Map(app);
        await app.StartAsync();
        var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
        using var client = new HttpClient();
        Assert.Equal("sixth", await client.GetStringAsync(address + "/sixth/health"));
        await app.StopAsync();
    }

    [Theory]
    [InlineData("{\"enabled\":{\"web\":false,\"sixth\":true},\"web\":true}")]
    [InlineData("{\"web\":true,\"enabled\":{\"web\":false,\"sixth\":true}}")]
    public void ExplicitInterfaceDictionaryWinsOverLegacyFlagsRegardlessOfJsonOrder(string json)
    {
        var settings = JsonSerializer.Deserialize<InterfaceSettings>(json, ConfigurationStore.JsonOptions)!;
        Assert.False(settings.Web);
        Assert.True(settings.IsEnabled("sixth"));
    }

    [Fact]
    public async Task NativeTuiPackageUsesTheClientsWidgetTypes()
    {
        using var directory = new TemporaryDirectory();
        Bundle(directory.Path, new SixthTuiPlugin());
        var widgets = typeof(Terminal.Gui.ViewBase.View).Assembly;
        File.Copy(widgets.Location, Path.Combine(directory.Path, "plugins", "sixth-native", Path.GetFileName(widgets.Location)));
        var packages = new PluginDirectory(Path.Combine(directory.Path, "host.json"), null,
            [typeof(ITuiPlugin).Assembly, widgets]).Read();
        var plugin = packages.Types["sixth-native"].GetCapability<ITuiPlugin>()!;
        Assert.NotSame(typeof(SixthTuiPlugin).Assembly, plugin.GetType().Assembly);
        await using var backend = new TerminalExtensionBackend("read,control,configure");
        var registry = new TuiPluginRegistry();
        registry.Register(plugin);
        var context = new TuiHostContext(backend, registry);
        using var tab = Assert.Single(registry.Tabs(context)).Create(context);
        using var panel = Assert.Single(registry.Panels).Create(context);
        Assert.Equal(widgets, panel.GetType().Assembly);
        Assert.IsAssignableFrom<Terminal.Gui.ViewBase.View>(tab);
        registry.SetEnabled(plugin.Id, false);
        Assert.Empty(registry.Tabs(context));
        Assert.Empty(registry.Panels);
    }

    private static void Bundle(string root, IPlugin plugin)
    {
        var assembly = plugin.GetType().Assembly.Location;
        var folder = Path.Combine(root, "plugins", plugin.Definition.Type);
        Directory.CreateDirectory(folder);
        var manifest = new PluginManifest("2.0.0", PluginManifest.CurrentApiVersion, Path.GetFileName(assembly), plugin.GetType().FullName!, plugin.Definition);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), JsonSerializer.Serialize(manifest, ConfigurationStore.JsonOptions));
        File.Copy(assembly, Path.Combine(folder, Path.GetFileName(assembly)));
        var dependencies = Path.ChangeExtension(assembly, ".deps.json");
        File.Copy(dependencies, Path.Combine(folder, Path.GetFileName(dependencies)));
    }
}
