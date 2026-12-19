using System.Text.Json;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Server;
using Sonatry.Storage.Sqlite;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class RuntimeReloadTests
{
    [Fact]
    public async Task EmbeddedArtifactHistoryUsesTheConfiguredScope()
    {
        using var directory = new TemporaryDirectory();
        var settings = Settings(directory.Path);
        settings.EnablePlugin("failure", false);
        var sessionId = Guid.NewGuid();
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            archive.SaveSession(new(sessionId, "Scoped history", SessionState.Completed, new(), [], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, 0, null));
            foreach (var scope in new[] { "local", "other" })
                archive.SaveArtifact(new(Guid.NewGuid(), sessionId, scope, "translation", 1, "synthetic", [],
                    new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { text = scope })));
        }
        await using var backend = new LocalTuiBackend(settings);
        var result = Assert.Single(await backend.ArtifactsAsync(sessionId, "translation", 0, 1));
        Assert.Equal("local", result.ScopeId);
    }

    [Fact]
    public async Task ServerKeepsReplacementAndReleasesArchiveWhenPreviousPluginCleanupFails()
    {
        using var directory = new TemporaryDirectory();
        var settings = Settings(directory.Path);
        var options = new ServerOptions(settings.Path, "http://127.0.0.1:19990", settings.Path + ".access", false);
        await using var workspace = new ServerWorkspace(options, settings, config => HostRuntime.Create(config, settings.Path, settings.ReadCatalog()));
        _ = workspace.Use(runtime => runtime.Sessions);
        settings.EnablePlugin("failure", false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.ReloadAsync());
        var session = workspace.Use(runtime => runtime.Sessions.Start(new("After reload", [new("audio", "selected.source", "synthetic")],
            runtime.Configuration.Profiles["selected"])));
        await workspace.UseAsync(async runtime => { await runtime.Sessions.WaitForCompletionAsync(session.Id); return true; });
        Assert.Equal(SessionState.Completed, session.Snapshot.State);
        Assert.NotEmpty(workspace.Use(runtime => runtime.Archive.Get(session.Id).Segments));
        await workspace.ReloadAsync();
        Assert.NotEmpty(workspace.Use(runtime => runtime.Archive.Get(session.Id).Segments));
    }

    [Fact]
    public async Task EmbeddedTuiKeepsReplacementAndReleasesArchiveWhenPreviousPluginCleanupFails()
    {
        using var directory = new TemporaryDirectory();
        var settings = Settings(directory.Path);
        await using var backend = new LocalTuiBackend(settings);
        _ = await backend.SessionsAsync();
        settings.EnablePlugin("failure", false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => backend.ReloadAsync());
        var session = await backend.StartFileAsync(Environment.GetEnvironmentVariable("SONATRY_TEST_WAV")!, "selected", "After reload", keepAudio: false);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        while ((await backend.ArchiveAsync()).SingleOrDefault(item => item.Id == session.Id)?.State != SessionState.Completed)
            await Task.Delay(10, timeout.Token);
        Assert.NotEmpty((await backend.TranscriptAsync(session.Id)).Segments);
        await backend.ReloadAsync();
        Assert.NotEmpty((await backend.TranscriptAsync(session.Id)).Segments);
    }

    private static ConfigurationService Settings(string directory)
    {
        var catalog = new PluginCatalog([new MinimalRuntimeTestPlugin(), new SqlitePlugin(), new CleanupFailurePlugin()]);
        var settings = new ConfigurationService(Path.Combine(directory, "config.json"), catalog);
        settings.Initialize(new(1, new()
        {
            ["selected"] = new("minimal-runtime", true, new()),
            ["sqlite"] = new("sqlite", true, new() { ["databasePath"] = "meetings.db" }),
            ["failure"] = new("cleanup-failure", true, new())
        }, new() { ["selected"] = new("selected", "selected.recognizer", SegmenterId: "selected.segmenter") },
            ActiveProfile: "selected", FileSourceId: "selected.source"));
        return settings;
    }
}
