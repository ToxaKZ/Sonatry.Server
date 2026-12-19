using System.Text.Json;
using Sonatry.Application;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class BackgroundJobTests
{
    [Fact]
    public async Task CompletedJobsRetainTheirArtifactAndUnexpectedFailuresAreSanitized()
    {
        await using var jobs = new BackgroundJobService();
        var artifact = Guid.NewGuid();
        var completed = jobs.Start(Guid.NewGuid(), "test", _ => Task.FromResult<Guid?>(artifact));
        var failed = jobs.Start(Guid.NewGuid(), "test", _ => throw new InvalidOperationException("private provider details"));

        var completedResult = await TerminalAsync(jobs, completed.Id);
        var failedResult = await TerminalAsync(jobs, failed.Id);

        Assert.Equal("completed", completedResult.Status);
        Assert.Equal(artifact, completedResult.ArtifactId);
        Assert.NotNull(completedResult.FinishedAt);
        Assert.Equal("failed", failedResult.Status);
        Assert.Equal("job_failed", failedResult.Error?.Code);
        Assert.DoesNotContain("private provider details", failedResult.Error!.Message);
        Assert.Equal(failed.Id.ToString(), failedResult.Error.CorrelationId);
        Assert.False(jobs.Busy);
    }

    [Fact]
    public async Task CancelingOneJobDoesNotInterruptAnother()
    {
        await using var jobs = new BackgroundJobService();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = jobs.Start(Guid.NewGuid(), "test", async token =>
        {
            firstStarted.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return null;
        });
        var second = jobs.Start(Guid.NewGuid(), "test", async token =>
        {
            secondStarted.SetResult();
            await secondRelease.Task.WaitAsync(token);
            return null;
        });
        await Task.WhenAll(firstStarted.Task, secondStarted.Task).WaitAsync(TimeSpan.FromSeconds(5));

        jobs.Cancel(first.Id);
        Assert.Equal("canceled", (await TerminalAsync(jobs, first.Id)).Status);
        Assert.Equal("running", jobs.Get(second.Id).Status);
        Assert.True(jobs.Busy);

        secondRelease.SetResult();
        Assert.Equal("completed", (await TerminalAsync(jobs, second.Id)).Status);
    }

    [Fact]
    public async Task ActiveJobsAreBoundedAndShutdownCancelsThem()
    {
        var jobs = new BackgroundJobService();
        var accepted = Enumerable.Range(0, BackgroundJobService.MaximumActiveJobs)
            .Select(_ => jobs.Start(Guid.NewGuid(), "test", async token =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return null;
            })).ToArray();

        var rejected = Assert.Throws<SonatryException>(() => jobs.Start(Guid.NewGuid(), "test", _ => Task.FromResult<Guid?>(null)));
        Assert.Equal("job_limit", rejected.Code);
        await jobs.DisposeAsync();

        Assert.All(accepted, job => Assert.Equal("canceled", jobs.Get(job.Id).Status));
        Assert.False(jobs.Busy);
        Assert.Throws<ObjectDisposedException>(() => jobs.Start(Guid.NewGuid(), "test", _ => Task.FromResult<Guid?>(null)));
        await jobs.DisposeAsync();
    }

    [Fact]
    public async Task ShutdownAwaitsOperationCleanup()
    {
        var jobs = new BackgroundJobService();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleaning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = jobs.Start(Guid.NewGuid(), "test", async token =>
        {
            started.SetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally
            {
                cleaning.SetResult();
                await release.Task;
            }
            return null;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var stopping = jobs.DisposeAsync().AsTask();
        await cleaning.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(stopping.IsCompleted);
        release.SetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("canceled", jobs.Get(job.Id).Status);
    }

    [Fact]
    public async Task HistoryEvictsOnlyTheOldestFinishedJob()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "jobs.json");
        var oldest = new JobSnapshot(Guid.NewGuid(), Guid.NewGuid(), "test", "completed", DateTimeOffset.UtcNow.AddDays(-10));
        var history = Enumerable.Range(1, BackgroundJobService.MaximumHistory - 1)
            .Select(index => new JobSnapshot(Guid.NewGuid(), Guid.NewGuid(), "test", "completed", oldest.CreatedAt.AddMinutes(index)))
            .Append(oldest).ToDictionary(job => job.Id);
        using (var store = new FileJobStore(path)) store.Write(history);
        await using var jobs = new BackgroundJobService(new FileJobStore(path));

        var current = jobs.Start(Guid.NewGuid(), "test", async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return null;
        });

        Assert.Equal(BackgroundJobService.MaximumHistory, jobs.List(0, BackgroundJobService.MaximumHistory).Count);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => jobs.Get(oldest.Id)).Code);
        Assert.Contains(jobs.Get(current.Id).Status, new[] { "pending", "running" });
    }

    [Fact]
    public async Task LegacyFileRecoversInterruptedJobsAndKeepsItsWireSchema()
    {
        using var directory = new TemporaryDirectory();
        var configuration = Path.Combine(directory.Path, "sonatry.json");
        var path = Path.Combine(directory.Path, "server-jobs.json");
        var id = Guid.NewGuid();
        var legacy = new Dictionary<Guid, object>
        {
            [id] = new
            {
                id, sessionId = Guid.NewGuid(), kind = "meeting-analysis", status = "running",
                createdAt = DateTimeOffset.UtcNow.AddMinutes(-1), finishedAt = (DateTimeOffset?)null,
                artifactId = (Guid?)null, error = (object?)null
            }
        };
        File.WriteAllText(path, JsonSerializer.Serialize(legacy));

        await using (var jobs = new BackgroundJobService(FileJobStore.ForConfiguration(configuration)))
        {
            var job = jobs.Get(id);
            Assert.Equal("interrupted", job.Status);
            Assert.Equal("host_interrupted", job.Error?.Code);
            Assert.NotNull(job.FinishedAt);
            Assert.False(jobs.Busy);
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var error = json.RootElement.GetProperty(id.ToString()).GetProperty("error");
            Assert.Equal(id.ToString(), error.GetProperty("correlationId").GetString());
            Assert.False(error.GetProperty("snapshotRequired").GetBoolean());
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        await using var restarted = new BackgroundJobService(FileJobStore.ForConfiguration(configuration));
        Assert.Equal("interrupted", restarted.Get(id).Status);
    }

    [Fact]
    public void ASecondFileOwnerCannotRecoverAnotherHostsRunningJob()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "jobs.json");
        using var first = new FileJobStore(path);
        var job = new JobSnapshot(Guid.NewGuid(), Guid.NewGuid(), "test", "running", DateTimeOffset.UtcNow);
        first.Write(new Dictionary<Guid, JobSnapshot> { [job.Id] = job });
        var bytes = File.ReadAllBytes(path);

        Assert.Equal("jobs_in_use", Assert.Throws<SonatryException>(() => new FileJobStore(path)).Code);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal("running", first.Read()[job.Id].Status);
    }

    [Fact]
    public void FailedRecoveryReleasesFileOwnership()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "jobs.json");
        File.WriteAllText(path, "invalid JSON");

        Assert.Throws<JsonException>(() => new BackgroundJobService(new FileJobStore(path)));

        using var nextOwner = new FileJobStore(path);
    }

    [Fact]
    public async Task FailedAcceptanceDoesNotStartOrRetainAJob()
    {
        var called = false;
        var store = new ControlledJobStore(_ => new IOException("disk unavailable"));
        await using var jobs = new BackgroundJobService(store);

        Assert.Throws<IOException>(() => jobs.Start(Guid.NewGuid(), "test", _ =>
        {
            called = true;
            return Task.FromResult<Guid?>(null);
        }));

        Assert.False(called);
        Assert.False(jobs.Busy);
        Assert.Empty(jobs.List());
    }

    [Fact]
    public async Task FailedRunningStatePersistenceStillFinishesAndReleasesTheJob()
    {
        var called = false;
        var store = new ControlledJobStore(write => write == 2 ? new IOException("disk unavailable") : null);
        await using var jobs = new BackgroundJobService(store);
        var job = jobs.Start(Guid.NewGuid(), "test", _ =>
        {
            called = true;
            return Task.FromResult<Guid?>(null);
        });

        var failed = await TerminalAsync(jobs, job.Id);

        Assert.Equal("failed", failed.Status);
        Assert.False(called);
        Assert.False(jobs.Busy);
        Assert.Equal("failed", store.Read()[job.Id].Status);
    }

    private static async Task<JobSnapshot> TerminalAsync(BackgroundJobService jobs, Guid id)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (jobs.Get(id).Status is "pending" or "running") await Task.Delay(10, deadline.Token);
        return jobs.Get(id);
    }
}
