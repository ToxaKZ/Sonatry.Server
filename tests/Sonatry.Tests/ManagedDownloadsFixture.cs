using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Server;

namespace Sonatry.Tests;

internal sealed class ManagedDownloadsFixture : IAsyncDisposable
{
    private readonly AnalysisJobs jobs;
    private readonly ServiceProvider services = new ServiceCollection().BuildServiceProvider();
    public string DirectoryPath { get; }
    public string DownloadsPath => Path.Combine(DirectoryPath, "downloads");
    public ServerWorkspace Workspace { get; }
    public ManagedDownloads Downloads { get; }
    public ServerOperations Server { get; }
    public ServerOperationCatalog Catalog { get; }
    public IMeetingArchive Archive { get; }
    public AccessIdentity Reader { get; } = new("download-reader", ["read"]);
    public AccessIdentity Owner { get; } = new("download-owner", ["read", "control", "configure"]);

    public ManagedDownloadsFixture()
    {
        DirectoryPath = Path.Combine(CanonicalTemporaryPath(), "sonatry-downloads-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        var path = Path.Combine(DirectoryPath, "config.json");
        var settings = RuntimeComposition.Configuration(path);
        settings.Initialize(BuiltInPlugins.Defaults());
        var options = new ServerOptions(path, "http://127.0.0.1:19177", Path.Combine(DirectoryPath, "server-access.json"), false);
        Workspace = new(options, settings, config => RuntimeComposition.Create(config, path, settings.ReadCatalog()));
        Archive = Workspace.Use(runtime => runtime.Services.GetRequiredService<IMeetingArchive>());
        Downloads = new(options, Workspace);
        var imports = new ManagedImports(options);
        jobs = new(options);
        Server = new(Workspace, imports, new(options), jobs, Downloads);
        Catalog = new(Server, imports, Downloads, services);
    }

    public TranscriptDocument SeedMeeting(string text = "Public fixture: решение о запуске")
    {
        var session = new SessionSnapshot(Guid.NewGuid(), "Public export fixture", SessionState.Completed, new(),
            [new("file", "wav", "private-source-location.wav")], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 1, null);
        Archive.SaveSession(session);
        Archive.SaveSegment(new(Guid.NewGuid(), session.Id, "file", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), text, "ru"));
        return Archive.Get(session.Id);
    }

    public async ValueTask DisposeAsync()
    {
        await jobs.DisposeAsync();
        await Workspace.DisposeAsync();
        await services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(DirectoryPath, recursive: true);
    }

    private static string CanonicalTemporaryPath()
    {
        var temporary = Path.GetFullPath(Path.GetTempPath());
        var current = Path.GetPathRoot(temporary)!;
        foreach (var part in Path.GetRelativePath(current, temporary).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = new DirectoryInfo(Path.Combine(current, part));
            current = directory.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? directory.FullName;
        }
        return current;
    }
}
