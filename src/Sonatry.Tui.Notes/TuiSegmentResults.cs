using Sonatry.Application;

namespace Sonatry.Tui;

public static class TuiSegmentResults
{
    public static IReadOnlyList<SegmentProcessingResult> Current(IEnumerable<DerivedArtifact> artifacts, Guid sessionId,
        IReadOnlyList<TranscriptSegment> transcript, string operation)
        => SegmentArtifactProjection.Current(artifacts, sessionId, transcript, operation);
}
