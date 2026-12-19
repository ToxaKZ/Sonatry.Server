using System.Text.Json;
using Sonatry.Api;
using Sonatry.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class ServerCommandPolicyTests
{
    [Fact]
    public async Task ArtifactHistoryFiltersTheActiveScopeBeforePagingForTypedAndCatalogCalls()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var meeting = fixture.SeedMeeting().Session.Id;
        var expected = new List<Guid>();
        fixture.Workspace.Use(runtime =>
        {
            for (var index = 0; index < 12; index++)
                foreach (var scope in new[] { runtime.Configuration.ScopeId, "other" })
                {
                    var id = Guid.NewGuid();
                    if (scope == runtime.Configuration.ScopeId) expected.Insert(0, id);
                    runtime.Artifacts.SaveArtifact(new(id, meeting, scope, "translation", 1, "synthetic", [],
                        new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { text = scope })));
                }
            return true;
        });
        var page = fixture.Server.Artifacts(fixture.Reader, meeting, "translation", 1, 3);
        Assert.Equal(expected.Skip(1).Take(3), page.Select(artifact => artifact.Id));
        var result = await fixture.Catalog.InvokeAsync(fixture.Reader, "segments.artifacts",
            new(JsonSerializer.SerializeToElement(new { sessionId = meeting, kind = "translation", offset = 4, limit = 3 })));
        Assert.Equal(expected.Skip(4).Take(3), result.Deserialize<DerivedArtifact[]>(ApiJson.Options)!.Select(artifact => artifact.Id));
    }

    [Fact]
    public async Task TypedAndCatalogConfigurationWritesRejectMissingOrStaleRevisions()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var first = fixture.Server.Configuration(fixture.Owner);
        var accepted = await fixture.Server.PutConfiguration(fixture.Owner,
            new(first.Configuration with { ScopeId = "another-scope" }) { ExpectedRevision = first.Revision });
        var stale = new ConfigurationUpdate(first.Configuration with { ActiveProfile = "capture" });

        var missing = await Assert.ThrowsAsync<SonatryException>(() => fixture.Server.PutConfiguration(fixture.Owner, stale));
        Assert.Equal("revision_conflict", missing.Code);
        var conflict = await Assert.ThrowsAsync<SonatryException>(() => fixture.Server.PutConfiguration(fixture.Owner,
            stale with { ExpectedRevision = first.Revision }));
        Assert.Equal("revision_conflict", conflict.Code);
        var catalog = await Assert.ThrowsAsync<SonatryException>(() => fixture.Catalog.InvokeAsync(fixture.Owner, "config.update",
            new(JsonSerializer.SerializeToElement(stale))));
        Assert.Equal("revision_conflict", catalog.Code);
        Assert.Equal("another-scope", fixture.Server.Configuration(fixture.Owner).Configuration.ScopeId);
        Assert.NotEqual(first.Revision, accepted.Revision);
    }

    [Fact]
    public async Task DestructiveCommandsRequireConfirmationBelowEveryTransport()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var meeting = fixture.SeedMeeting().Session.Id;
        var deletion = await Assert.ThrowsAsync<SonatryException>(() => fixture.Server.DeleteMeeting(fixture.Owner, meeting));
        Assert.Equal("confirmation_required", deletion.Code);
        Assert.Equal(meeting, fixture.Archive.Get(meeting).Session.Id);
        Assert.Equal("confirmation_required", Assert.Throws<SonatryException>(() => fixture.Server.CancelJob(fixture.Owner, Guid.NewGuid())).Code);
        var cancellation = await Assert.ThrowsAsync<SonatryException>(() => fixture.Server.CancelSessionAsync(fixture.Owner, Guid.NewGuid()));
        Assert.Equal("confirmation_required", cancellation.Code);
        Assert.Equal("confirmation_required", Assert.Throws<SonatryException>(() => fixture.Server.RemoveCredential(fixture.Owner, "synthetic")).Code);

        await fixture.Server.DeleteMeeting(fixture.Owner, meeting, confirmed: true);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Archive.Get(meeting)).Code);
    }

    [Fact]
    public async Task NotesEditingRequiresTheExactSnapshotRevisionForTypedAndCatalogCalls()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var meeting = fixture.SeedMeeting().Session.Id;
        var initial = fixture.Server.NotesSnapshot(fixture.Reader, meeting);
        var edited = fixture.Server.SetNotes(fixture.Owner, meeting, "First edit", initial.Revision);
        Assert.Equal(initial.Revision + 1, edited.Revision);
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() => fixture.Server.SetNotes(fixture.Owner, meeting, "Missing revision")).Code);
        Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() => fixture.Server.SetNotes(fixture.Owner, meeting, "Stale edit", initial.Revision)).Code);
        var failed = await Assert.ThrowsAsync<SonatryException>(() => fixture.Catalog.InvokeAsync(fixture.Owner, "notes.set",
            new(JsonSerializer.SerializeToElement(new { sessionId = meeting, text = "Stale catalog edit", expectedRevision = initial.Revision }))));
        Assert.Equal("revision_conflict", failed.Code);
        Assert.Equal("First edit", fixture.Server.NotesSnapshot(fixture.Reader, meeting).Text);
    }

    [Fact]
    public async Task StartCommandsCheckReadAccessBeforeResolvingInputsOrStartingCapture()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var actor = new AccessIdentity("control-only", ["control"]);
        var fileError = Assert.Throws<SonatryException>(() => fixture.Server.CreateSession(actor, new(Guid.NewGuid(), "start-file")));
        var captureError = await Assert.ThrowsAsync<SonatryException>(() => fixture.Server.StartCapture(actor, new([], "start-capture"), default));

        Assert.Equal("forbidden", fileError.Code);
        Assert.Equal("forbidden", captureError.Code);
        Assert.DoesNotContain(fixture.Catalog.List(actor), op => op.Id is "sessions.start" or "sources.start");
        Assert.Contains(fixture.Catalog.List(actor), op => op.Id == "sessions.stop");
        Assert.False(File.Exists(Path.Combine(fixture.DirectoryPath, "server-commands.json")));
    }

    [Fact]
    public async Task InvalidSelectionsDoNotReserveTheIdempotencyKey()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var command = new CreateSessionCommand(Guid.NewGuid(), "reusable-validation-key", ProfileId: "missing-profile");
        Assert.Equal("invalid_profile", Assert.Throws<SonatryException>(() => fixture.Server.CreateSession(fixture.Owner, command)).Code);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Server.CreateSession(fixture.Owner, command with { ProfileId = null })).Code);
        Assert.False(File.Exists(Path.Combine(fixture.DirectoryPath, "server-commands.json")));
    }
}
