using Sonatry.Presentation;
using Xunit;

namespace Sonatry.Tests;

public sealed class WorkspacePanelLifecycleTests
{
    [Fact]
    public async Task CompletedTimedOutReadsReleaseTheirSlotsWithoutRepeatingTheOriginalContext()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var providers = Enumerable.Range(0, 32).Select(index => new ControlledWorkspacePanel("panel-" + index, async (_, _) =>
        {
            await release.Task;
            return new PanelContent([new("text", "Ready")]);
        })).ToArray();
        await using var service = new PanelService(providers);
        var reads = providers.SelectMany(provider => Enumerable.Range(0, 4).Select(_ =>
            service.ReadAsync(provider.Definition.Id, new("session", Guid.NewGuid())))).ToArray();
        Assert.All(await Task.WhenAll(reads), result => Assert.NotNull(result.Error));
        release.TrySetResult();
        PanelSnapshot? next = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            next = await service.ReadAsync("panel-0", new("session", Guid.NewGuid()));
            if (next.Error is null) break;
            await Task.Delay(10);
        }
        Assert.Null(next!.Error);
        Assert.Equal("Ready", next.Content!.Blocks[0].Text);
    }

    [Fact]
    public async Task CancelingOneCallerDoesNotCancelAnotherReaderOfTheSameReferences()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var provider = new ControlledWorkspacePanel("panel", async (_, token) =>
        {
            Interlocked.Increment(ref calls); started.TrySetResult();
            await release.Task.WaitAsync(token);
            return new PanelContent([new("text", "Shared")]);
        });
        await using var service = new PanelService([provider]);
        var id = Guid.NewGuid(); var source = new SourceReference(Guid.NewGuid(), 1);
        using var cancellation = new CancellationTokenSource();
        var first = service.ReadAsync("panel", new("session", id) { Sources = [source] }, cancellation.Token);
        await started.Task;
        var second = service.ReadAsync("panel", new("session", id) { Sources = [source] });
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        release.TrySetResult();
        Assert.Null((await second).Error);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task DisposingTheServiceCancelsPendingProviderWork()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = false;
        var provider = new ControlledWorkspacePanel("panel", async (_, token) =>
        {
            started.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            finally { canceled = token.IsCancellationRequested; }
            return new PanelContent([]);
        });
        var service = new PanelService([provider]);
        var read = service.ReadAsync("panel", new("session"));
        await started.Task;
        await service.DisposeAsync();
        Assert.True(canceled);
        Assert.NotNull((await read).Error);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => service.ReadAsync("panel", new("session")));
    }

    [Fact]
    public async Task AnnotationCannotUseAnUnrequestedSegmentRevision()
    {
        var source = new SourceReference(Guid.NewGuid(), 2);
        var provider = new ControlledWorkspacePanel("panel", (_, _) => Task.FromResult(new PanelContent([])
        { Annotations = [new(new(source.SegmentId, 1), "Old revision")] }));
        await using var service = new PanelService([provider]);
        var snapshot = await service.ReadAsync("panel", new("session", Guid.NewGuid()) { Sources = [source] });
        Assert.Null(snapshot.Content);
        Assert.Contains("requested segment revisions", snapshot.Error);
    }
}
