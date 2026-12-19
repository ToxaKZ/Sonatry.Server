using System.Text.Json;
using Sonatry.Web.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class WebTranslationReaderTests
{
    [Fact]
    public async Task OlderTranscriptPageUsesOneSourceFilteredQueryInsteadOfScanningHistory()
    {
        var session = Guid.NewGuid(); var segmentId = Guid.NewGuid();
        var segment = new TranscriptSegment(segmentId, session, "file", TimeSpan.Zero, TimeSpan.FromSeconds(1), "Original", "en", Revision: 2);
        DerivedArtifact Artifact(Guid source, int revision, string text) => new(Guid.NewGuid(), session, "local", "translation", 1,
            "hash", [new(source, revision)], new("test", "local", true), DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new SegmentProcessingResult(text, "ru", "translation", new(source, revision), [])));
        var data = Enumerable.Range(0, 510).Select(_ => Artifact(Guid.NewGuid(), 1, "unrelated")).ToList();
        data.Add(Artifact(segmentId, 1, "stale")); data.Add(Artifact(segmentId, 2, "Перевод"));
        var calls = 0;
        IReadOnlyList<DerivedArtifact> Read(string _, IReadOnlyList<SourceReference> sources)
        { calls++; return data.Where(artifact => sources.Contains(artifact.Sources[0])).ToArray(); }
        var reader = new WebTranslationReader();
        var result = await reader.ReadAsync(session, ["translation"], [segment], Read, CancellationToken.None);
        Assert.Equal("Перевод", Assert.Single(result).Text);
        Assert.Equal(1, calls);
        var before = calls;
        var cached = await reader.ReadAsync(session, ["translation"], [segment], Read, CancellationToken.None);
        Assert.Equal("Перевод", Assert.Single(cached).Text);
        Assert.Equal(before + 1, calls);
    }

    [Fact]
    public async Task ChangedSourceRevisionCannotReuseCachedTranslation()
    {
        var session = Guid.NewGuid(); var id = Guid.NewGuid();
        var segment = new TranscriptSegment(id, session, "file", TimeSpan.Zero, TimeSpan.FromSeconds(1), "Original", "en");
        var result = new SegmentProcessingResult("Перевод", "ru", "translation", new(id, 1), []);
        var artifact = new DerivedArtifact(Guid.NewGuid(), session, "local", "translation", 1, "hash", [new(id, 1)], new("test", "local", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(result));
        IReadOnlyList<DerivedArtifact> Read(string _, IReadOnlyList<SourceReference> sources)
            => sources.Contains(artifact.Sources[0]) ? [artifact] : [];
        var reader = new WebTranslationReader();
        Assert.Single(await reader.ReadAsync(session, ["translation"], [segment], Read, CancellationToken.None));
        Assert.Empty(await reader.ReadAsync(session, ["translation"], [segment with { Revision = 2 }], Read, CancellationToken.None));
    }
}
