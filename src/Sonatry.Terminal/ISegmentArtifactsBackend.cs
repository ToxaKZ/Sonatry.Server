namespace Sonatry.Tui;

public interface ISegmentArtifactsBackend
{
    Task<IReadOnlyList<DerivedArtifact>> ArtifactsForSourcesAsync(Guid sessionId, string kind,
        IReadOnlyList<SourceReference> sources, CancellationToken token = default);
}
