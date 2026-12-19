using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;
using Sonatry.Core;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class HostAudioTests : IAudioFrameObserver
{
    private readonly List<SessionState> statesDuringFlush = [];
    private CallSession? session;

    [Fact]
    public async Task FailedFlushHappensOnceBeforeTheFinalStateIsPublished()
    {
        using var directory = new TemporaryDirectory();
        var profile = new SessionProfile("test", "test.recognizer", SegmenterId: "test.segmenter");
        var config = new HostConfiguration(1, new() { ["test"] = new("minimal-runtime", true, new()) },
            new() { ["test"] = profile }, ActiveProfile: "test", ArchiveId: "disabled", FileSourceId: "test.source");
        await using var runtime = HostRuntime.Create(config, Path.Combine(directory.Path, "host.json"),
            new([new MinimalRuntimeTestPlugin()]), (services, _) => services.AddSingleton<IAudioFrameObserver>(this));
        session = runtime.Host.CreateSession(new("Synthetic", [new("audio", "test.source", "synthetic")], profile));
        await session.CancelAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(CallSession.IsTerminal(Assert.Single(statesDuringFlush)));
        Assert.Equal(SessionState.Failed, session.Snapshot.State);
        Assert.Equal("flush_failed", session.Snapshot.Failure?.Code);
    }

    void IAudioFrameObserver.Observe(AudioFrame frame) { }

    void IAudioFrameObserver.Flush(Guid sessionId)
    {
        statesDuringFlush.Add(session!.Snapshot.State);
        throw new SonatryException("flush_failed", "Synthetic flush failure.");
    }
}
