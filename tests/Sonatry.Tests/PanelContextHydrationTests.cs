using Sonatry.Presentation;
using Xunit;

namespace Sonatry.Tests;

public sealed class PanelContextHydrationTests
{
    [Fact]
    public void HostSnapshotReplacesClientDataAndHydratesOnlyOwnedSourceReferences()
    {
        var document = Document();
        var source = new SourceReference(document.Segments[0].SegmentId, document.Segments[0].Revision);
        var forged = document.Session with { Title = "Forged client title", Id = Guid.NewGuid() };
        var hydrated = PanelContextHydration.Hydrate(new("session", document.Session.Id, Session: forged)
        { Sources = [source], SelectedSource = source }, document);
        Assert.Equal(document.Session.Title, hydrated.Session!.Title);
        Assert.Equal(document.Session.Id, hydrated.Session.Id);
        Assert.Equal("managed-audio", hydrated.Session.Tracks[0].Location);
        Assert.Equal(source, Assert.Single(hydrated.Sources));
        Assert.Equal(source, hydrated.SelectedSource);
    }

    [Fact]
    public void ForeignAndStaleReferencesCannotBeInjectedIntoPanelContext()
    {
        var document = Document();
        var source = document.Segments[0];
        foreach (var reference in new[] { new SourceReference(Guid.NewGuid(), 1), new SourceReference(source.SegmentId, source.Revision + 1) })
        {
            var requested = new PanelContext("session", document.Session.Id) { SelectedSource = reference };
            Assert.Equal("revision_conflict", Assert.Throws<SonatryException>(() => PanelContextHydration.Hydrate(requested, document)).Code);
        }
    }

    [Fact]
    public void SourceContextRequiresASessionAndIsBoundedBeforeLookup()
    {
        var reference = new SourceReference(Guid.NewGuid(), 1);
        Assert.Equal("invalid_panel_context", Assert.Throws<SonatryException>(() => PanelContextHydration.Hydrate(
            new("session") { Sources = [reference] }, null)).Code);
        Assert.Equal("invalid_panel_context", Assert.Throws<SonatryException>(() => PanelContextHydration.Hydrate(
            new("session", Guid.NewGuid()) { Sources = Enumerable.Repeat(reference, 101).ToArray() }, null)).Code);
    }

    private static TranscriptDocument Document()
    {
        var id = Guid.NewGuid();
        var segment = new TranscriptSegment(Guid.NewGuid(), id, "file", TimeSpan.Zero, TimeSpan.FromSeconds(1), "Synthetic public text", "en");
        return new(1, new(id, "Host-owned title", SessionState.Completed, new(), [new("file", "wav", "/private/source.wav")],
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 1, null), [segment]);
    }
}
