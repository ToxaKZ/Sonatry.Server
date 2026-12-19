using Sonatry.Notes;
using Sonatry.Application;
using Sonatry.Automation;
using Sonatry.Presentation;
using Sonatry.Storage.Sqlite;
using Xunit;

namespace Sonatry.Tests;

public sealed class FollowUpWorkflowTests
{
    [Fact]
    public async Task RepeatedPreparationKeepsOneProposalAndReviewSurvivesReopening()
    {
        using var directory = new TemporaryDirectory();
        var sessionId = Guid.NewGuid();
        FollowUpProposal reviewed;
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            var (workflow, analysis, _) = Setup(archive, sessionId);
            var artifact = await analysis.AnalyzeAsync(sessionId, "project", []);
            Assert.Null(workflow.Get(sessionId).Proposal);
            var prepared = workflow.Prepare(sessionId);
            Assert.Equal(artifact.Id, prepared.AnalysisId);
            Assert.Equal("Generated draft", prepared.Body);
            Assert.Equal(FollowUpState.PendingReview, prepared.State);
            Assert.Equal(prepared, workflow.Prepare(sessionId));

            reviewed = workflow.Review(sessionId, prepared.Id, prepared.Revision, FollowUpState.Accepted);
            Assert.Equal(prepared.Id, reviewed.Id);
            Assert.Equal(2, reviewed.Revision);
        }

        using var reopened = new SqliteMeetingArchive(directory.Database);
        var restored = new FollowUpWorkflow("review", "project", "test-analysis", reopened, reopened);
        Assert.True(restored.Get(sessionId).IsCurrent);
        Assert.Equal(reviewed, restored.Prepare(sessionId));
        Assert.NotNull(reviewed.ReviewedAt);
        Assert.Null(new FollowUpWorkflow("review", "other-project", "test-analysis", reopened, reopened).Get(sessionId).Proposal);
    }

    [Fact]
    public async Task AnalysisTriggerReusesUnchangedDraftAndStaleProposalsCannotBeAccepted()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var sessionId = Guid.NewGuid();
        var (workflow, analysis, segment) = Setup(archive, sessionId, automatic: true);
        await analysis.AnalyzeAsync(sessionId, "project", []);
        var first = Assert.IsType<FollowUpProposal>(workflow.Get(sessionId).Proposal);
        await analysis.AnalyzeAsync(sessionId, "project", []);
        Assert.Equal(first, workflow.Get(sessionId).Proposal);

        analysis.EditDraft(sessionId, "Edited body");
        Assert.False(workflow.Get(sessionId).IsCurrent);
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(
            () => workflow.Review(sessionId, first.Id, first.Revision, FollowUpState.Accepted)).Code);
        var replacement = workflow.Prepare(sessionId);
        Assert.NotEqual(first.Id, replacement.Id);
        Assert.Equal("Edited body", replacement.Body);
        var rejected = workflow.Review(sessionId, replacement.Id, replacement.Revision, FollowUpState.Rejected);
        await analysis.AnalyzeAsync(sessionId, "project", []);
        Assert.Equal(rejected, workflow.Get(sessionId).Proposal);

        archive.SaveSegment(segment with { Revision = 2, Text = "The deadline changed." });
        Assert.False(workflow.Get(sessionId).IsCurrent);
        Assert.Equal("follow_up_unavailable", Assert.Throws<SonatryException>(() => workflow.Prepare(sessionId)).Code);
        archive.Delete(sessionId);
        Assert.Empty(archive.ListSessionArtifacts(sessionId, "follow-up:project:review"));
    }

    [Fact]
    public async Task PanelRequiresConfirmationOfTheVersionThatWasPresented()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var sessionId = Guid.NewGuid();
        var (workflow, analysis, _) = Setup(archive, sessionId);
        await analysis.AnalyzeAsync(sessionId, "project", []);
        var panels = new PanelService([new FollowUpPanel("review", () => workflow)]);
        var context = new PanelContext("follow-up", sessionId);
        var input = new Dictionary<string, string>();
        await panels.InvokeAsync("review", context, "prepare", input, confirmed: false);
        var panel = await panels.ReadAsync("review", context);
        var accept = Assert.Single(panel.Content!.Actions!, action => action.Id.StartsWith("accept:", StringComparison.Ordinal));
        await panels.InvokeAsync("review", context, "prepare", input, confirmed: false);
        Assert.Equal(accept, Assert.Single((await panels.ReadAsync("review", context)).Content!.Actions!, action => action.Id.StartsWith("accept:", StringComparison.Ordinal)));
        Assert.Equal("confirmation_required", (await Assert.ThrowsAsync<SonatryException>(
            () => panels.InvokeAsync("review", context, accept.Id, input, confirmed: false))).Code);

        analysis.EditDraft(sessionId, "Revised before confirmation");
        Assert.Equal("not_found", (await Assert.ThrowsAsync<SonatryException>(
            () => panels.InvokeAsync("review", context, accept.Id, input, confirmed: true))).Code);
        Assert.Equal(FollowUpState.PendingReview, workflow.Get(sessionId).Proposal!.State);
    }

    private static (FollowUpWorkflow Workflow, MeetingAnalysisService Analysis, TranscriptSegment Segment) Setup(
        SqliteMeetingArchive archive, Guid sessionId, bool automatic = false)
    {
        archive.SaveSession(new(sessionId, "Documentation", SessionState.Completed, new(), [new("file", "wav", "synthetic.wav")], DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow, 1, 1, null));
        var segment = new TranscriptSegment(Guid.NewGuid(), sessionId, "file", TimeSpan.Zero, TimeSpan.FromSeconds(2),
            "Alice will write the documentation by Friday.", "en");
        archive.SaveSegment(segment);
        var analyzer = new TestMeetingAnalyzer(segment);
        var workflow = new FollowUpWorkflow("review", "project", analyzer.Id, archive, archive);
        return (workflow, new MeetingAnalysisService(archive, archive, () => analyzer, analyzer.Id, automatic ? [workflow] : [], "project"), segment);
    }
}
