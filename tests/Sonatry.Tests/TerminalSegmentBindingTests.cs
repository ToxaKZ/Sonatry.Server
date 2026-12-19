using System.Text.Json;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalSegmentBindingTests
{
    [Fact]
    public void OlderTranscriptWindowKeepsItsTranslationsWithoutReadingNewestArtifactPages()
    {
        var backend = new TerminalExtensionBackend("read", segmentCount: 600, postprocessors: ["translator"]);
        backend.Artifacts = backend.Segments.Select(segment => Artifact(segment, "Translation " + segment.Start.TotalSeconds, revision: 1))
            .Reverse().ToArray();
        var registry = new TuiPluginRegistry();
        var plugin = new TuiTranslationPlugin();
        registry.Register(plugin);
        var context = new TuiHostContext(backend, registry, backend.Capabilities);
        using var shell = new TuiShell(context);
        shell.SelectSession(backend.Session.Id);
        context.NavigateTranscript(0);

        Assert.Equal(0, context.SegmentOffset);
        Assert.Equal("Перевод: Translation 0", Assert.Single(registry.Annotate(context, backend.Segment)));
        Assert.Contains(backend.ArtifactQueries, sources => sources.Contains(new SourceReference(backend.Segment.SegmentId, 1)));
        Assert.All(backend.ArtifactQueries, sources => Assert.InRange(sources.Count, 1, 100));
    }

    [Fact]
    public void TranslationUsesOnlyLatestResultForCurrentSessionSegmentAndRevision()
    {
        var id = Guid.NewGuid();
        var segment = new TranscriptSegment(Guid.NewGuid(), id, "system", TimeSpan.Zero, TimeSpan.FromSeconds(5), "Original", "en", Revision: 2);
        var old = Artifact(segment, "old revision", revision: 1);
        var wrongSession = Artifact(segment, "other meeting") with { SessionId = Guid.NewGuid() };
        var wrongOperation = Artifact(segment, "context", operation: "context");
        var earlier = Artifact(segment, "earlier translation") with { CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1) };
        var current = Artifact(segment, "current translation");
        var malformed = current with { Id = Guid.NewGuid(), Content = JsonSerializer.SerializeToElement(new { wrong = "schema" }) };

        var result = Assert.Single(TuiSegmentResults.Current([old, wrongSession, wrongOperation, earlier, current, malformed], id, [segment], "translation"));
        Assert.Equal("current translation", result.Text);
        Assert.Equal(new SourceReference(segment.SegmentId, 2), result.Source);
        Assert.Empty(TuiSegmentResults.Current([current], id, [segment with { Revision = 3 }], "translation"));
    }

    private static DerivedArtifact Artifact(TranscriptSegment segment, string text, int revision = 2, string operation = "translation")
    {
        var result = new SegmentProcessingResult(text, "ru", operation, new(segment.SegmentId, revision), [], segment.Start, segment.End);
        return new(Guid.NewGuid(), segment.SessionId, "test", "translator", revision, "hash", [result.Source], new("test", "test", true),
            DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(result));
    }
}
