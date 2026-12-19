namespace Sonatry.LegacyImport;

internal sealed record LegacyArchive(IReadOnlyList<LegacySession> Sessions, IReadOnlyList<TranscriptSegment> Segments,
    IReadOnlyList<DerivedArtifact> Artifacts, IReadOnlyList<Obligation> Obligations, IReadOnlyList<LegacyNotes> Notes,
    IReadOnlyList<LegacyAudio> Audio);
