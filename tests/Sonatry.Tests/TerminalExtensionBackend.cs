using System.Text.Json;
using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Presentation;
using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class TerminalExtensionBackend : ITuiBackend, ISegmentArtifactsBackend
{
    private readonly bool includeSession;
    public HostCapabilities Capabilities { get; set; }
    public Task? SessionListGate { get; set; }
    public IReadOnlyList<DerivedArtifact> Artifacts { get; set; } = [];
    public List<IReadOnlyList<SourceReference>> ArtifactQueries { get; } = [];
    public Func<PanelContext, IReadOnlyList<PanelSnapshot>>? PanelReader { get; set; }
    public SessionSnapshot Session { get; }
    public SessionSnapshot OtherSession { get; }
    public TranscriptSegment OtherSegment { get; }
    public IReadOnlyList<TranscriptSegment> Segments { get; }
    public TranscriptSegment Segment => Segments[0];
    public string ConnectionLabel => "Extension contract test";
    public bool IsEmbedded => true;

    public TerminalExtensionBackend(string? permissions, string scope = ExternalTuiTestModule.Scope, bool includeSession = true, int segmentCount = 1,
        IReadOnlyList<string>? postprocessors = null)
    {
        this.includeSession = includeSession;
        var profile = new SessionProfile("test", "test-recognizer", Postprocessors: postprocessors);
        var id = Guid.NewGuid();
        Segments = Enumerable.Range(0, segmentCount).Select(index => new TranscriptSegment(Guid.NewGuid(), id, "system",
            TimeSpan.FromSeconds(index), TimeSpan.FromSeconds(index + 1), "Test transcript " + index, "en")).ToArray();
        Session = new(id, "Test session", SessionState.Completed, profile, [new("system", "test-source", "unused")],
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, Segments.Count, null);
        OtherSession = Session with { Id = Guid.NewGuid(), Title = "Other test session", SegmentCount = 1 };
        OtherSegment = Segment with { SessionId = OtherSession.Id, SegmentId = Guid.NewGuid(), Text = "Other test transcript" };
        Capabilities = new(Guid.NewGuid(), scope, [], new Dictionary<string, SessionProfile> { [profile.Id] = profile },
            profile.Id, false, 1024, [], permissions?.Split(','));
    }
    public Task<HostCapabilities> CapabilitiesAsync() => Task.FromResult(Capabilities);
    public async Task<IReadOnlyList<SessionSnapshot>> SessionsAsync()
    {
        if (SessionListGate is { } gate) await gate;
        return includeSession ? [Session, OtherSession] : [];
    }
    public Task<TranscriptPage> TranscriptAsync(Guid id, int offset = 0, int limit = 50)
    {
        var session = id == Session.Id ? Session : id == OtherSession.Id ? OtherSession : throw new InvalidOperationException("Unexpected test session.");
        IReadOnlyList<TranscriptSegment> segments = id == Session.Id ? Segments : [OtherSegment];
        var page = segments.Skip(offset).Take(limit).ToArray();
        return Task.FromResult(new TranscriptPage(session, page, offset, limit, offset + page.Length < segments.Count ? offset + page.Length : null));
    }
    public Task<IReadOnlyList<DerivedArtifact>> ArtifactsForSourcesAsync(Guid sessionId, string kind,
        IReadOnlyList<SourceReference> sources, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArtifactQueries.Add(sources.ToArray());
        return Task.FromResult<IReadOnlyList<DerivedArtifact>>(Artifacts.Where(artifact => artifact.SessionId == sessionId &&
            artifact.Kind == kind && sources.Contains(artifact.Sources[0])).ToArray());
    }

    // These tests exercise display extensions; any processing or external operation is an error.
    public Task<IReadOnlyList<SessionSnapshot>> ArchiveAsync(int offset = 0, int limit = 50) => throw Unexpected();
    public Task DeleteMeetingAsync(Guid id) => throw Unexpected();
    public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int offset = 0, int limit = 50) => throw Unexpected();
    public Task<SessionSnapshot> StartFileAsync(string path, string profile, string title, bool keepAudio) => throw Unexpected();
    public Task StopAsync(Guid id) => throw Unexpected();
    public Task CancelAsync(Guid id) => throw Unexpected();
    public Task<IReadOnlyList<AudioCaptureStatus>> CaptureAsync() => throw Unexpected();
    public Task<AudioCapturePermission> PermissionAsync(string sourceId) => throw Unexpected();
    public Task<SessionSnapshot> StartCaptureAsync(string title, IReadOnlyList<AudioCaptureSelection> selections, string profile) => throw Unexpected();
    public Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context)
        => PanelReader is null ? throw Unexpected() : Task.FromResult(PanelReader(context));
    public Task InvokePanelAsync(string panelId, PanelContext context, PanelAction action, IReadOnlyDictionary<string, string> input) => throw Unexpected();
    public Task<ConfigurationSnapshot> ConfigurationAsync() => throw Unexpected();
    public Task MutateAsync(ConfigurationMutation mutation) => throw Unexpected();
    public Task ReloadAsync() => throw Unexpected();
    public Task<IReadOnlyList<string>> CredentialsAsync() => throw Unexpected();
    public Task SetCredentialAsync(string name, string value) => throw Unexpected();
    public Task RemoveCredentialAsync(string name) => throw Unexpected();
    public Task<IReadOnlyList<DerivedArtifact>> ArtifactsAsync(Guid id, string kind, int offset = 0, int limit = 50) => throw Unexpected();
    public Task<IReadOnlyList<JobSnapshot>> JobsAsync() => throw Unexpected();
    public Task<JobSnapshot> CancelJobAsync(Guid id) => throw Unexpected();
    public Task<IReadOnlyList<string>> AudioTracksAsync(Guid id) => throw Unexpected();
    public Task DownloadAudioAsync(Guid id, string trackId, string path) => throw Unexpected();
    private static InvalidOperationException Unexpected() => new("Unexpected backend operation in a TUI extension contract test.");
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
