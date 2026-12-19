using Microsoft.Data.Sqlite;
using Sonatry.Notes;
using Sonatry.Storage.Sqlite;
using System.Text.Json;
using Xunit;

namespace Sonatry.Tests;

public sealed class ArtifactIntegrityTests
{
    [Fact]
    public async Task FailedOptionalObserverDoesNotFailSavedAnalysisAndReportsASanitizedWarning()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        var analyzer = new TestMeetingAnalyzer(segment);
        var next = new ExternalNotesObserver();
        var service = new MeetingAnalysisService(archive, archive, () => analyzer, analyzer.Id, [new ThrowingNotesObserver(), next], "project");
        var artifact = await service.AnalyzeAsync(segment.SessionId, "project", []);
        Assert.Equal(artifact.Id, next.LastArtifactId);
        Assert.Equal(artifact.Id, archive.GetLatestArtifact(segment.SessionId, analyzer.Id, "project")!.Id);
        var warning = Assert.Single(service.Get(segment.SessionId).Warnings);
        Assert.Equal("analysis_observer_failed", warning.Code);
        Assert.Equal(nameof(ThrowingNotesObserver), warning.Observer);
        Assert.DoesNotContain("Private transcript", JsonSerializer.Serialize(warning), StringComparison.Ordinal);
        var clean = new MeetingAnalysisService(archive, archive, analyzer, "project");
        await clean.AnalyzeAsync(segment.SessionId, "project", []);
        Assert.Empty(service.Get(segment.SessionId).Warnings);
    }

    [Fact]
    public async Task ConcurrentDraftAndGoalEditsRejectAStaleWriteAndAllowAnExplicitRetry()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        var analyzer = new TestMeetingAnalyzer(segment);
        var initialService = new MeetingAnalysisService(archive, archive, analyzer, "project");
        var initial = await initialService.AnalyzeAsync(segment.SessionId, "project", []);
        using var reads = new Barrier(2);
        var store = new CoordinatedArtifactStore(archive, reads);
        var draftService = new MeetingAnalysisService(archive, store, analyzer, "project");
        var goalService = new MeetingAnalysisService(archive, store, analyzer, "project");
        static string? Edit(Func<DerivedArtifact> action)
        {
            try { action(); return null; }
            catch (SonatryException error) { return error.Code; }
        }
        var draft = Task.Factory.StartNew(() => Edit(() => draftService.EditDraft(segment.SessionId, "User draft", initial.Version)), TaskCreationOptions.LongRunning);
        var goal = Task.Factory.StartNew(() => Edit(() => goalService.EditGoal(segment.SessionId, "Documentation", "unknown", initial.Version)), TaskCreationOptions.LongRunning);
        var outcomes = await Task.WhenAll(draft, goal);
        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome == "revision_conflict");
        var latest = initialService.Get(segment.SessionId).Artifact;
        Assert.Equal(2, latest.Version);
        Assert.Equal(2, archive.ListSessionArtifacts(segment.SessionId, analyzer.Id, scopeId: "project").Count);
        if (outcomes[0] is not null) initialService.EditDraft(segment.SessionId, "User draft", latest.Version);
        else initialService.EditGoal(segment.SessionId, "Documentation", "unknown", latest.Version);
        var content = initialService.Get(segment.SessionId).Artifact.Content.Deserialize<MeetingAnalysisContent>()!;
        Assert.Equal("User draft", content.FollowUp);
        Assert.Equal("unknown", Assert.Single(content.Goals).Status);
        Assert.Equal(3, initialService.Get(segment.SessionId).Artifact.Version);
    }

    [Fact]
    public async Task FailedCommitRollsBackTheAnalysisAndAllProposalChanges()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        var service = new MeetingAnalysisService(archive, archive, new TestMeetingAnalyzer(segment), "project");
        var previous = await service.AnalyzeAsync(segment.SessionId, "project", []);
        var existing = Assert.Single(service.TaskProposals(segment.SessionId, "project"));
        archive.SaveObligation(existing with { Revision = 2, Status = "confirmed" }, existing.Revision);
        var added = existing with { Id = Guid.NewGuid(), Text = "New task", ProposedText = "New task" };
        var candidate = previous with { Id = Guid.NewGuid(), Version = previous.Version + 1 };
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() => archive.CommitArtifact(candidate, previous.Version,
            [new(added), new(existing with { Revision = 2, Status = "superseded" }, existing.Revision)])).Code);
        Assert.Equal(previous.Id, archive.GetLatestArtifact(segment.SessionId, previous.Kind, "project")!.Id);
        var tasks = archive.ListObligations("project", segment.SessionId);
        Assert.Equal(existing.Id, Assert.Single(tasks).Id);
        Assert.Equal("confirmed", tasks[0].Status);
        Assert.Single(archive.ListSessionArtifacts(segment.SessionId, previous.Kind, scopeId: "project"));
    }

    [Fact]
    public async Task AnalysisVersionsAndUserEditsRemainIndependentAcrossScopes()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        var analyzer = new TestMeetingAnalyzer(segment);
        var first = new MeetingAnalysisService(archive, archive, analyzer, "first");
        var second = new MeetingAnalysisService(archive, archive, analyzer, "second");
        await first.AnalyzeAsync(segment.SessionId, "first", []);
        first.EditDraft(segment.SessionId, "First scope draft", 1);
        await second.AnalyzeAsync(segment.SessionId, "second", []);
        second.EditDraft(segment.SessionId, "Second scope draft", 1);
        Assert.Equal("First scope draft", first.Get(segment.SessionId).Artifact.Content.Deserialize<MeetingAnalysisContent>()!.FollowUp);
        Assert.Equal("Second scope draft", second.Get(segment.SessionId).Artifact.Content.Deserialize<MeetingAnalysisContent>()!.FollowUp);
        Assert.Single(archive.ListArtifacts("first", analyzer.Id));
        Assert.Single(archive.ListArtifacts("second", analyzer.Id));
        await first.AnalyzeAsync(segment.SessionId, "first", []);
        Assert.Equal(3, first.Get(segment.SessionId).Artifact.Version);
        Assert.Equal(2, second.Get(segment.SessionId).Artifact.Version);
        Assert.Equal("First scope draft", first.Get(segment.SessionId).Artifact.Content.Deserialize<MeetingAnalysisContent>()!.FollowUp);
        Assert.Equal("second", first.Get(segment.SessionId, "second").Artifact.ScopeId);
    }

    [Fact]
    public void NotesRejectAStaleRevisionAndKeepTheirRevisionAcrossRestart()
    {
        using var directory = new TemporaryDirectory();
        Guid id;
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            id = CreateMeeting(archive).SessionId;
            Assert.Equal(new MeetingNotesSnapshot("", 0), archive.GetNotesSnapshot(id));
            Assert.Equal(new MeetingNotesSnapshot("First", 1), archive.UpdateNotes(id, "First", 0));
            Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() => archive.UpdateNotes(id, "Stale", 0)).Code);
            archive.SetNotes(id, "Legacy SDK edit");
            Assert.Equal(new MeetingNotesSnapshot("Legacy SDK edit", 2), archive.GetNotesSnapshot(id));
        }
        using var reopened = new SqliteMeetingArchive(directory.Database);
        Assert.Equal(new MeetingNotesSnapshot("Legacy SDK edit", 2), reopened.GetNotesSnapshot(id));
        Assert.Equal(new MeetingNotesSnapshot("Next", 3), reopened.UpdateNotes(id, "Next", 2));
    }

    [Fact]
    public async Task ConcurrentRetentionRegistersOneOwnedCopyAndCleansUpFailedCopies()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        using var wav = new TemporaryWav();
        var id = CreateMeeting(archive).SessionId;
        await Task.WhenAll(Task.Run(() => archive.RetainAudio(id, "file", wav.Path)), Task.Run(() => archive.RetainAudio(id, "file", wav.Path)));
        var retained = Assert.Single(archive.GetAudio(id));
        Assert.Equal(File.ReadAllBytes(wav.Path), File.ReadAllBytes(retained.Path));
        Assert.Single(Directory.GetFiles(directory.Database + ".audio", "*.pcm", SearchOption.AllDirectories));
        Assert.Throws<SonatryException>(() => archive.RetainAudio(id, "missing", Path.Combine(directory.Path, "missing.wav")));
        Assert.Single(archive.GetAudio(id));
        Assert.Single(Directory.GetFiles(directory.Database + ".audio", "*.pcm", SearchOption.AllDirectories));
    }

    [Fact]
    public void ExactSourceQueryFindsOldResultsWithoutMatchingTheirContextOrOtherScopes()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        var source = new SourceReference(segment.SegmentId, segment.Revision);
        var original = Artifact(segment.SessionId, "first", [source]);
        archive.SaveArtifact(original);
        var latest = original with { Id = Guid.NewGuid(), Content = JsonSerializer.SerializeToElement(new { text = "Latest translation" }) };
        archive.SaveArtifact(latest);
        for (var index = 0; index < 240; index++)
        {
            var unrelated = segment with { SegmentId = Guid.NewGuid(), Text = "Unrelated primary source" };
            archive.SaveSegment(unrelated);
            archive.SaveArtifact(Artifact(segment.SessionId, "first", [new(unrelated.SegmentId, 1), source]));
        }
        archive.SaveArtifact(Artifact(segment.SessionId, "second", [source]));
        Assert.Equal(latest.Id, Assert.Single(archive.FindSessionArtifacts(segment.SessionId, "translation", [source, source], "first")).Id);
        Assert.Empty(archive.FindSessionArtifacts(segment.SessionId, "translation", [source with { Revision = 2 }], "first"));
        Assert.Empty(archive.FindSessionArtifacts(Guid.NewGuid(), "translation", [source], "first"));
        Assert.Empty(archive.FindSessionArtifacts(segment.SessionId, "other-kind", [source], "first"));
        Assert.Equal("second", Assert.Single(archive.FindSessionArtifacts(segment.SessionId, "translation", [source], "second")).ScopeId);
        Assert.Empty(archive.FindSessionArtifacts(segment.SessionId, "translation", [], "first"));
        Assert.Equal("invalid_sources", Assert.Throws<SonatryException>(() => archive.FindSessionArtifacts(segment.SessionId, "translation", Enumerable.Repeat(source, 101).ToArray())).Code);
        archive.Delete(segment.SessionId);
        Assert.Empty(archive.FindSessionArtifacts(segment.SessionId, "translation", [source], "first"));
    }

    [Fact]
    public void MissingExactSourceRejectsAnArtifactWithoutChangingNotes()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var segment = CreateMeeting(archive);
        archive.SetNotes(segment.SessionId, "Preserved notes");
        var artifact = Artifact(segment.SessionId, "first", [new(Guid.NewGuid(), 1)]);
        Assert.Equal("invalid_source", Assert.Throws<SonatryException>(() => archive.SaveArtifact(artifact)).Code);
        Assert.Null(archive.GetLatestArtifact(segment.SessionId, artifact.Kind, "first"));
        Assert.Equal("Preserved notes", archive.GetNotes(segment.SessionId));
    }

    private static TranscriptSegment CreateMeeting(SqliteMeetingArchive archive)
    {
        var id = Guid.NewGuid();
        archive.SaveSession(new(id, "Synthetic meeting", SessionState.Completed, new(), [new("file", "wav", "synthetic.wav")], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 1, null));
        var segment = new TranscriptSegment(Guid.NewGuid(), id, "file", TimeSpan.Zero, TimeSpan.FromSeconds(1), "Alice will write the documentation.", "en");
        archive.SaveSegment(segment);
        return segment;
    }

    private static DerivedArtifact Artifact(Guid sessionId, string scope, IReadOnlyList<SourceReference> sources)
        => new(Guid.NewGuid(), sessionId, scope, "translation", 1, "synthetic", sources, new("test", "none", true), DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new { text = "Synthetic translation" }));
}
