using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Core;
using Sonatry.Net.Host;
using Sonatry.Notes;
using Sonatry.Storage.Sqlite;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void GenericPlatformAssembliesDoNotReferenceProductCompositionOrConcretePlugins()
    {
        var forbidden = new[]
        {
            "Sonatry.Asr.", "Sonatry.Audio.", "Sonatry.Providers.", "Sonatry.Analysis.",
            "Sonatry.Storage.", "Sonatry.Text.", "Sonatry.Automation", "Sonatry.Notes",
            "Sonatry.Composition", "Sonatry.Tui.Notes"
        };
        foreach (var assembly in new[] { typeof(CoreHost).Assembly, typeof(SessionService).Assembly,
            typeof(HostRuntime).Assembly, typeof(TuiShell).Assembly })
        {
            var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();
            Assert.DoesNotContain(references, reference => forbidden.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal)));
        }
    }

    [Fact]
    public async Task ExplicitMinimalCatalogRunsSessionWithoutNotesOrDefaultPlugins()
    {
        using var directory = new TemporaryDirectory();
        var configuration = MinimalConfiguration();
        var catalog = new PluginCatalog([new MinimalRuntimeTestPlugin()]);
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "sonatry.json"), catalog);

        Assert.Null(runtime.Services.GetService<MeetingAnalysisService>());
        Assert.Equal(3, runtime.Host.Modules.Count);
        var session = runtime.Sessions.Start(new("Selected modules", [new("audio", "selected.source", "synthetic")], configuration.Profiles["selected"]));
        await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromMinutes(2));

        Assert.Equal(SessionState.Completed, session.Snapshot.State);
        Assert.NotEmpty(session.Transcript);
        Assert.Contains(session.Transcript, segment => segment.Text.Contains("country", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task NotesCompositionAddsProductServiceToAnExplicitCatalog()
    {
        using var directory = new TemporaryDirectory();
        var configuration = MinimalConfiguration() with { ArchiveId = "archive" };
        configuration.Plugins["archive"] = new("sqlite", true, new() { ["databasePath"] = "meetings.db" });
        var catalog = new PluginCatalog([new MinimalRuntimeTestPlugin(), new SqlitePlugin()]);
        await using var runtime = RuntimeComposition.Create(configuration, Path.Combine(directory.Path, "sonatry.json"), catalog);

        Assert.NotNull(runtime.Services.GetRequiredService<MeetingAnalysisService>());
        var session = runtime.Sessions.Start(new("Notes composition", [new("audio", "selected.source", "synthetic")], configuration.Profiles["selected"]));
        await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(SessionState.Completed, runtime.Archive.Get(session.Id).Session.State);
    }

    [Fact]
    public void DefaultCompositionChoosesRegistrationsOwnedByPluginPackages()
    {
        var composition = typeof(BuiltInPlugins).Assembly;
        var hosting = typeof(HostRuntime).Assembly;
        Assert.NotEmpty(BuiltInPlugins.Catalog.Types);
        foreach (var plugin in BuiltInPlugins.Catalog.Types.Values)
        {
            Assert.NotEqual(composition, plugin.GetType().Assembly);
            Assert.NotEqual(hosting, plugin.GetType().Assembly);
        }
    }

    private static HostConfiguration MinimalConfiguration() => new(1,
        new() { ["selected"] = new("minimal-runtime", true, new()) },
        new() { ["selected"] = new("selected", "selected.recognizer", SegmenterId: "selected.segmenter") },
        ActiveProfile: "selected", ArchiveId: "disabled", FileSourceId: "selected.source");
}
