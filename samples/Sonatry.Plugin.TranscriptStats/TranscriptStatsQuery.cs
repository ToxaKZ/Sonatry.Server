namespace Sonatry.Samples;

internal sealed class TranscriptStatsQuery(string instanceId, int minimumWords, ISessionReader sessions)
{
    public string Id => instanceId;
    public TranscriptStats Read(Guid sessionId)
    {
        var matching = sessions.GetTranscript(sessionId).Segments.Where(segment => segment.IsFinal)
            .Select(segment => segment.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length)
            .Where(words => words >= minimumWords).ToArray();
        return new(minimumWords, matching.Length, matching.Sum(words => (long)words));
    }

    public IReadOnlyList<TranscriptSegment> ReadSources(Guid sessionId, IReadOnlyList<SourceReference> sources)
    {
        var requested = sources.ToHashSet();
        return sessions.GetTranscript(sessionId).Segments.Where(segment => requested.Contains(new(segment.SegmentId, segment.Revision))).ToArray();
    }

}
