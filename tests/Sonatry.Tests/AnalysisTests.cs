using Sonatry.Notes;
using System.Net;
using System.Text;
using System.Text.Json;
using Sonatry.Analysis.Meetings;
using Sonatry.Application;
using Sonatry.Providers.OpenAICompatible;
using Sonatry.Storage.Sqlite;
using Xunit;

namespace Sonatry.Tests;

public sealed class AnalysisTests
{
    [Fact]
    public async Task ProviderIsReplaceableAndGuessedOwnerDeadlineAreRemoved()
    {
        var input = Input("Alice will write the documentation by Friday.");
        var provider = new TestTextProvider(_ => JsonSerializer.Serialize(new
        {
            summary = "Documentation is planned.",
            decisions = Array.Empty<object>(),
            tasks = new[] { new { text = "Write documentation", sources = new[] { 1 }, owner = "Bob", due = "2030-01-01" } },
            openQuestions = Array.Empty<object>(),
            followUp = "Please review the documentation plan.",
            goals = Array.Empty<object>(),
            conflicts = Array.Empty<object>()
        }));
        var result = await new MeetingAnalyzer(provider).AnalyzeAsync(input, default);
        Assert.Null(Assert.Single(result.Tasks).Owner); Assert.Null(result.Tasks[0].Due);
        Assert.Equal(input.Document.Segments[0].SegmentId, result.Tasks[0].Sources[0].SegmentId);
        Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task UnknownEvidenceAndInvalidResponsesAreRejected()
    {
        var provider = new TestTextProvider(_ => Raw([999]));
        Assert.Equal("invalid_analysis", (await Assert.ThrowsAsync<SonatryException>(() =>
            new MeetingAnalyzer(provider).AnalyzeAsync(Input("A decision was made."), default))).Code);
        var invalid = new TestTextProvider(_ => "{}");
        Assert.Equal("invalid_analysis", (await Assert.ThrowsAsync<SonatryException>(() =>
            new MeetingAnalyzer(invalid).AnalyzeAsync(Input("A decision was made."), default))).Code);
    }

    [Fact]
    public async Task BatchLimitCountsOnlyThePromptSentToTheProvider()
    {
        var first = Input(new string('a', 450));
        var segment = Assert.Single(first.Document.Segments);
        var doc = first.Document with { Segments = [segment, segment with { SegmentId = Guid.NewGuid() }] };
        var provider = new TestTextProvider(_ => Raw([1, 2]));
        var analyzer = new MeetingAnalyzer(provider, options: new(MaxBatchCharacters: 1000, MaxBatches: 1));
        var result = await analyzer.AnalyzeAsync(new(doc, []), default);
        Assert.True(Assert.Single(provider.Requests).UserPrompt.Length <= 1000);
        Assert.Equal(2, Assert.Single(result.Decisions).Sources.Count);
    }

    [Fact]
    public async Task MergeCannotInventCitationsAbsentFromItsInput()
    {
        var first = Input(new string('a', 400));
        var segment = Assert.Single(first.Document.Segments);
        var doc = first.Document with
        {
            Segments = [segment, segment with { SegmentId = Guid.NewGuid() },
                segment with { SegmentId = Guid.NewGuid(), Text = new string('b', 700) }]
        };
        var provider = new TestTextProvider(request =>
        {
            using var prompt = JsonDocument.Parse(request.UserPrompt);
            var item = prompt.RootElement.GetProperty("data")[0];
            return item.TryGetProperty("source", out var source) ? Raw([source.GetInt32()]) : Raw([2]);
        });
        var analyzer = new MeetingAnalyzer(provider, options: new(MaxBatchCharacters: 1000));
        var error = await Assert.ThrowsAsync<SonatryException>(() => analyzer.AnalyzeAsync(new(doc, []), default));
        Assert.Equal("invalid_analysis", error.Code);
        Assert.Equal(3, provider.Calls);
    }

    [Fact]
    public async Task LongMeetingUsesBoundedMapAndReduceWithCitations()
    {
        var first = Input(new string('a', 3000));
        var doc = first.Document with
        {
            Segments = [first.Document.Segments[0], first.Document.Segments[0] with
            { SegmentId = Guid.NewGuid(), Start = TimeSpan.FromSeconds(2), End = TimeSpan.FromSeconds(4), Text = new string('b', 3000) }]
        };
        var provider = new TestTextProvider(request =>
        {
            using var prompt = JsonDocument.Parse(request.UserPrompt);
            var data = prompt.RootElement.GetProperty("data");
            var sources = data.EnumerateArray().SelectMany(item => item.TryGetProperty("source", out var number) ?
                new[] { number.GetInt32() } : item.GetProperty("decisions")[0].GetProperty("sources").EnumerateArray().Select(n => n.GetInt32())).ToArray();
            return Raw(sources);
        });
        var result = await new MeetingAnalyzer(provider).AnalyzeAsync(new(doc, []), default);
        Assert.Equal(3, provider.Calls);
        Assert.Equal(2, Assert.Single(result.Decisions).Sources.Count);
        Assert.All(provider.Requests, request => Assert.True(request.UserPrompt.Length <= provider.Descriptor.MaxInputCharacters));
    }

    [Fact]
    public async Task UserCorrectionsStableObligationsAndStalenessSurviveAnalysisAndRestart()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var input = Input("Alice will write the documentation by Friday.");
        archive.SaveSession(input.Document.Session); archive.SaveSegment(input.Document.Segments[0]);
        var analyzer = new TestMeetingAnalyzer(input.Document.Segments[0]);
        var service = new MeetingAnalysisService(archive, archive, analyzer, "project-a");
        await service.AnalyzeAsync(input.Document.Session.Id, "project-a", ["Documentation"]);
        var obligation = Assert.Single(service.Obligations("project-a"));
        Assert.Empty(service.Obligations("project-b"));
        service.EditObligation(obligation, "User task title", "Anton", null, "confirmed");
        service.EditDraft(input.Document.Session.Id, "User follow-up draft");
        service.EditGoal(input.Document.Session.Id, "Documentation", "unknown");
        analyzer.Text = "Prepare documentation";
        await service.AnalyzeAsync(input.Document.Session.Id, "project-a", ["Documentation"]);
        var after = Assert.Single(service.Obligations("project-a"));
        Assert.Equal(obligation.Id, after.Id); Assert.Equal("User task title", after.Text); Assert.Equal("confirmed", after.Status);
        Assert.Equal("Anton", after.Owner); Assert.Equal("Prepare documentation", after.ProposedText);
        var content = service.Get(input.Document.Session.Id).Artifact.Content.Deserialize<MeetingAnalysisContent>()!;
        Assert.Equal("User follow-up draft", content.FollowUp); Assert.True(content.FollowUpUserEdited);
        Assert.True(Assert.Single(content.Goals).UserEdited); Assert.Equal("unknown", content.Goals[0].Status);
        Assert.False(service.Get(input.Document.Session.Id).IsStale);
        archive.SaveSegment(input.Document.Segments[0] with { Revision = 2, Text = "The plan changed." });
        Assert.True(service.Get(input.Document.Session.Id).IsStale);
        Assert.Throws<SonatryException>(() => service.EditObligation(obligation, "stale write", null, null, "completed"));
    }

    [Fact]
    public async Task TaskReviewsKeepDecisionsAndExactSourcesAcrossRestartAndReanalysis()
    {
        using var directory = new TemporaryDirectory();
        var input = Input("Alice will write the documentation by Friday and add screenshots.");
        var sessionId = input.Document.Session.Id;
        var segment = Assert.Single(input.Document.Segments);
        var source = new SourceReference(segment.SegmentId, segment.Revision);
        var first = new ProposedTask("Write documentation", [source], "Alice", "Friday");
        var second = new ProposedTask("Add screenshots", [source], "Alice", null);
        var analyzer = new TestMeetingAnalyzer(segment) { Tasks = [first, second, first] };
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            archive.SaveSession(input.Document.Session);
            archive.SaveSegment(segment);
            var service = new MeetingAnalysisService(archive, archive, analyzer, "project-a");
            await service.AnalyzeAsync(sessionId, "project-a", []);
            var proposals = service.TaskProposals(sessionId, "project-a");
            Assert.Equal(2, proposals.Count);
            var accept = proposals.Single(proposal => proposal.Text == first.Text);
            var reject = proposals.Single(proposal => proposal.Text == second.Text);
            Assert.Equal(source, Assert.Single(accept.Sources));
            Assert.Empty(service.TaskProposals(sessionId, "project-b"));
            Assert.Equal("not_found", Assert.Throws<SonatryException>(() =>
                service.ReviewTaskProposal(sessionId, "project-b", accept.Id, accept.Revision, "accepted")).Code);
            Assert.Equal("not_found", Assert.Throws<SonatryException>(() =>
                service.ReviewTaskProposal(Guid.NewGuid(), "project-a", accept.Id, accept.Revision, "accepted")).Code);
            var accepted = service.ReviewTaskProposal(sessionId, "project-a", accept.Id, accept.Revision, "accepted");
            Assert.Equal("confirmed", accepted.Status);
            Assert.Equal(accepted.Revision, service.ReviewTaskProposal(sessionId, "project-a", accept.Id, accept.Revision, "accepted").Revision);
            Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() =>
                service.ReviewTaskProposal(sessionId, "project-a", accept.Id, accept.Revision, "rejected")).Code);
            Assert.Equal("rejected", service.ReviewTaskProposal(sessionId, "project-a", reject.Id, reject.Revision, "rejected").Status);
        }

        using var reopened = new SqliteMeetingArchive(directory.Database);
        var restored = new MeetingAnalysisService(reopened, reopened, analyzer, "project-a");
        await restored.AnalyzeAsync(sessionId, "project-a", []);
        var after = restored.TaskProposals(sessionId, "project-a");
        Assert.Equal(2, after.Count);
        Assert.Equal("confirmed", after.Single(item => item.Text == first.Text).Status);
        Assert.Equal("rejected", after.Single(item => item.Text == second.Text).Status);
        Assert.All(after, item => { Assert.Equal(2, item.Revision); Assert.Equal(source, Assert.Single(item.Sources)); });
        var agenda = JsonSerializer.SerializeToElement(restored.Agenda("project-a"));
        Assert.Equal(first.Text, Assert.Single(agenda.GetProperty("Obligations").EnumerateArray()).GetProperty("Text").GetString());

        analyzer.Tasks = [first with { Due = "Monday" }, second];
        await restored.AnalyzeAsync(sessionId, "project-a", []);
        var changed = restored.TaskProposals(sessionId, "project-a");
        Assert.Equal(3, changed.Count);
        Assert.Equal("Monday", Assert.Single(changed, item => item.Status == "proposed").Due);
        Assert.Equal("Friday", Assert.Single(changed, item => item.Status == "confirmed").Due);
        Assert.Single(changed, item => item.Status == "rejected");
    }

    [Fact]
    public async Task TaskAcceptanceRejectsChangedEvidenceAndSupersededProposals()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        var input = Input("Alice will write the documentation by Friday.");
        var sessionId = input.Document.Session.Id;
        var segment = Assert.Single(input.Document.Segments);
        archive.SaveSession(input.Document.Session);
        archive.SaveSegment(segment);
        var analyzer = new TestMeetingAnalyzer(segment);
        var service = new MeetingAnalysisService(archive, archive, analyzer, "project-a");
        await service.AnalyzeAsync(sessionId, "project-a", []);
        var original = Assert.Single(service.TaskProposals(sessionId, "project-a"));

        archive.SaveSegment(segment with { Revision = 2, Text = "Alice will review the documentation by Friday." });
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() =>
            service.ReviewTaskProposal(sessionId, "project-a", original.Id, original.Revision, "accepted")).Code);
        analyzer.Tasks = [new("Review documentation", [new(segment.SegmentId, 2)], "Alice", "Friday")];
        await service.AnalyzeAsync(sessionId, "project-a", []);
        var updated = service.TaskProposals(sessionId, "project-a");
        var obsolete = Assert.Single(updated, item => item.Status == "superseded");
        Assert.Equal(original.Id, obsolete.Id);
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() =>
            service.ReviewTaskProposal(sessionId, "project-a", obsolete.Id, obsolete.Revision, "accepted")).Code);
        var fresh = Assert.Single(updated, item => item.Status == "proposed");
        Assert.Equal(2, Assert.Single(fresh.Sources).Revision);
        Assert.Equal("confirmed", service.ReviewTaskProposal(sessionId, "project-a", fresh.Id, fresh.Revision, "accepted").Status);
    }

    [Fact]
    public async Task HttpProviderEnforcesExplicitRemoteOptInTimeoutCancellationAndJson()
    {
        using var http = new HttpClient(new StubHttpHandler(async token => { await Task.Delay(Timeout.Infinite, token); return new(HttpStatusCode.OK); }));
        Assert.Throws<SonatryException>(() => new OpenAICompatibleProvider(http, new(new Uri("https://example.com/v1/"), "model")));
        var provider = new OpenAICompatibleProvider(http, new(new Uri("http://127.0.0.1:1/v1/"), "local", TimeoutSeconds: 1));
        var request = new JsonGenerationRequest("System", "User", JsonSerializer.SerializeToElement(new { type = "object" }));
        Assert.Equal("provider_timeout", (await Assert.ThrowsAsync<SonatryException>(() => provider.GenerateJsonAsync(request, default))).Code);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GenerateJsonAsync(request, cancellation.Token));
        using var invalidHttp = new HttpClient(new StubHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent("not-json", Encoding.UTF8, "application/json") })));
        var invalid = new OpenAICompatibleProvider(invalidHttp, new(new Uri("http://localhost:1/v1/"), "local"));
        Assert.Equal("invalid_provider_response", (await Assert.ThrowsAsync<SonatryException>(() => invalid.GenerateJsonAsync(request, default))).Code);
    }

    private static MeetingAnalysisInput Input(string text)
    {
        var session = new SessionSnapshot(Guid.NewGuid(), "Meeting", SessionState.Completed, new(), [new("file", "wav", "file.wav")],
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 1, null);
        return new(new(1, session, [new(Guid.NewGuid(), session.Id, "file", TimeSpan.Zero, TimeSpan.FromSeconds(2), text, "en")]), []);
    }
    private static string Raw(int[] sources) => JsonSerializer.Serialize(new
    {
        summary = "A decision was made.",
        decisions = new[] { new { text = "A decision", sources } },
        tasks = Array.Empty<object>(),
        openQuestions = Array.Empty<object>(),
        followUp = "Please review the decision.",
        goals = Array.Empty<object>(),
        conflicts = Array.Empty<object>()
    });
}
