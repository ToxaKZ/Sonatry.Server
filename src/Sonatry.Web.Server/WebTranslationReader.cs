using Sonatry.Application;

namespace Sonatry.Web.Server;

public sealed class WebTranslationReader
{
    public async Task<IReadOnlyList<SegmentProcessingResult>> ReadAsync(Guid sessionId, IReadOnlyList<string> processors,
        IReadOnlyList<TranscriptSegment> segments, Func<string, IReadOnlyList<SourceReference>, IReadOnlyList<DerivedArtifact>> read,
        CancellationToken cancellationToken)
    {
        var combined = new List<SegmentProcessingResult>();
        var sources = segments.Select(segment => new SourceReference(segment.SegmentId, segment.Revision)).ToArray();
        if (sources.Length == 0) return combined;
        foreach (var processor in processors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var artifacts = read(processor, sources);
            combined.AddRange(SegmentArtifactProjection.Current(artifacts, sessionId, segments, "translation"));
            await Task.Yield();
        }
        return combined;
    }
}
