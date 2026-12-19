using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Storage.Sqlite;
using Xunit;

namespace Sonatry.Tests;

public sealed class SessionFailureCleanupTests
{
    [Fact]
    public async Task DisposingUnusedRuntimeDoesNotOpenItsArchive()
    {
        using var directory = new TemporaryDirectory();
        using var owner = new SqliteMeetingArchive(directory.Database);
        var configuration = new HostConfiguration(1,
            new() { ["sqlite"] = new("sqlite", true, new() { ["databasePath"] = directory.Database }) },
            new() { ["local"] = new() });
        var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "config.json"), new PluginCatalog([new SqlitePlugin()]));
        await runtime.DisposeAsync();
    }

    [Fact]
    public async Task FailedObserverDoesNotPreventDisposingEarlierSingletonResources()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Configuration();
        var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "config.json"), new PluginCatalog([new MinimalRuntimeTestPlugin()]), (services, _) =>
        {
            services.AddSingleton<ShutdownProbe>();
            services.AddSingleton<ISessionObserver, FaultedLifecycleObserver>();
        });
        var resource = runtime.Services.GetRequiredService<ShutdownProbe>();
        try
        {
            var sessions = runtime.Sessions;
            var session = sessions.Start(new("Synthetic", [new("file", "selected.source", "synthetic")], configuration.Profiles["selected"]));
            await sessions.WaitForCompletionAsync(session.Id);
            await Assert.ThrowsAsync<InvalidOperationException>(() => sessions.WaitForObserversAsync(session.Id));
            await runtime.DisposeAsync();
            Assert.NotEmpty(sessions.CleanupFailures);
            Assert.True(resource.Disposed, "The earlier singleton remained undisposed after a session observer failed.");
        }
        finally
        {
            await runtime.DisposeAsync();
            resource.Dispose();
        }
    }



    [Fact]
    public async Task FailedObserverCleanupDoesNotPreventArchiveDeletion()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var configuration = Configuration();
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "config.json"), new PluginCatalog([new MinimalRuntimeTestPlugin()]));
        await using var sessions = new SessionService(runtime.Host, archive, [new FaultedForgetObserver()]);
        var session = sessions.Start(new("Synthetic", [new("file", "selected.source", "synthetic")], configuration.Profiles["selected"]));
        await sessions.WaitForCompletionAsync(session.Id);
        await sessions.WaitForObserversAsync(session.Id);
        var service = new ArchiveService(archive, runtime.Host, sessions);
        await service.DeleteAsync(session.Id);
        Assert.Empty(archive.List());
    }

    [Fact]
    public async Task FailedObserverTaskDoesNotPreventArchiveDeletion()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var configuration = Configuration();
        await using var runtime = HostRuntime.Create(configuration, Path.Combine(directory.Path, "config.json"), new PluginCatalog([new MinimalRuntimeTestPlugin()]));
        await using var sessions = new SessionService(runtime.Host, archive, [new FaultedLifecycleObserver()]);
        var session = sessions.Start(new("Synthetic", [new("file", "selected.source", "synthetic")], configuration.Profiles["selected"]));
        await sessions.WaitForCompletionAsync(session.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sessions.WaitForObserversAsync(session.Id));
        var service = new ArchiveService(archive, runtime.Host, sessions);
        await service.DeleteAsync(session.Id);
        Assert.Empty(archive.List());
        Assert.NotEmpty(sessions.CleanupFailures);
    }
    private static HostConfiguration Configuration() => new(1,
        new() { ["selected"] = new("minimal-runtime", true, new()) },
        new() { ["selected"] = new("selected", "selected.recognizer", SegmenterId: "selected.segmenter") },
        ActiveProfile: "selected", ArchiveId: "disabled", FileSourceId: "selected.source");

}
