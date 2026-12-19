namespace Sonatry.LegacyImport;

internal static class LegacyValidation
{
    internal static void Validate(LegacyArchive archive)
    {
        var sessions = archive.Sessions.ToDictionary(value => value.Snapshot.Id);
        var segments = archive.Segments.ToDictionary(value => (value.SegmentId, value.Revision));
        foreach (var value in archive.Segments)
        {
            if (!sessions.TryGetValue(value.SessionId, out var session) || !session.Snapshot.Tracks.Any(track => track.Id == value.TrackId))
                throw new ImportException("missing_legacy_track", "A transcript or audio track is absent from its session snapshot.");
            if (value.Revision < 1 || value.Start < TimeSpan.Zero || value.End <= value.Start)
                throw new ImportException("invalid_legacy_segment", "A transcript has an invalid revision or interval.");
            if (value.Start.Ticks % 10 != 0 || value.End.Ticks % 10 != 0)
                throw new ImportException("unsupported_time_precision", "A legacy timestamp cannot be represented exactly in native microseconds; import was stopped without rounding it.");
            if (value.End.Ticks / 10 > 9_007_199_254_740_991)
                throw new ImportException("unsupported_time_range", "A legacy timestamp exceeds the native .NET/JavaScript-safe range; import was stopped without truncating it.");
        }
        long missing = 0;
        foreach (var artifact in archive.Artifacts)
        {
            if (!sessions.ContainsKey(artifact.SessionId)) throw new ImportException("missing_legacy_session", "An artifact has no stored session.");
            foreach (var source in artifact.Sources)
                if (!segments.TryGetValue((source.SegmentId, source.Revision), out var segment) || segment.SessionId != artifact.SessionId) missing++;
        }
        foreach (var obligation in archive.Obligations)
        {
            if (!sessions.ContainsKey(obligation.SessionId) || obligation.Revision < 1)
                throw new ImportException("invalid_legacy_obligation", "A task has no session or has an invalid revision.");
            foreach (var source in obligation.Sources)
                if (!segments.TryGetValue((source.SegmentId, source.Revision), out var segment) || segment.SessionId != obligation.SessionId) missing++;
        }
        if (missing != 0)
            throw new ImportException("missing_source_revision", $"{missing} exact source references have no stored revision. Legacy history cannot be reconstructed; no destination was published.");
        foreach (var notes in archive.Notes)
            if (!sessions.ContainsKey(notes.SessionId) || notes.Revision < 1)
                throw new ImportException("invalid_legacy_notes", "Notes have no session or have an invalid revision.");
        foreach (var audio in archive.Audio)
            if (!sessions.TryGetValue(audio.SessionId, out var session) || !session.Snapshot.Tracks.Any(track => track.Id == audio.TrackId))
                throw new ImportException("missing_legacy_track", "A transcript or audio track is absent from its session snapshot.");
    }
}
