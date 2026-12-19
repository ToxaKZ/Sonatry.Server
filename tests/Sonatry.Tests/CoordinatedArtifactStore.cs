namespace Sonatry.Tests;

internal sealed class CoordinatedArtifactStore(IArtifactStore inner, Barrier reads) : IArtifactStore, INotesStore
{
    private int readCount;
    public void RegisterSession(SessionSnapshot snapshot) => inner.RegisterSession(snapshot);
    public void DeleteSessionArtifacts(Guid sessionId) => inner.DeleteSessionArtifacts(sessionId);

    public DerivedArtifact? GetLatestArtifact(Guid sessionId, string kind, string? scopeId = null)
    {
        var result = inner.GetLatestArtifact(sessionId, kind, scopeId);
        if (Interlocked.Increment(ref readCount) <= 2 && !reads.SignalAndWait(TimeSpan.FromSeconds(10)))
            throw new TimeoutException("Concurrent artifact reads did not complete.");
        return result;
    }

    public void SaveArtifact(DerivedArtifact artifact, int? expectedVersion = null) => inner.SaveArtifact(artifact, expectedVersion);
    public void CommitArtifact(DerivedArtifact artifact, int expectedVersion, IReadOnlyList<ObligationWrite> obligations)
        => ((INotesStore)inner).CommitArtifact(artifact, expectedVersion, obligations);
    public IReadOnlyList<DerivedArtifact> ListArtifacts(string scopeId, string kind, int limit = 50) => inner.ListArtifacts(scopeId, kind, limit);
    public IReadOnlyList<DerivedArtifact> ListSessionArtifacts(Guid sessionId, string kind, int offset = 0, int limit = 50, string? scopeId = null)
        => inner.ListSessionArtifacts(sessionId, kind, offset, limit, scopeId);
    public IReadOnlyList<DerivedArtifact> FindSessionArtifacts(Guid sessionId, string kind, IReadOnlyList<SourceReference> sources, string? scopeId = null)
        => inner.FindSessionArtifacts(sessionId, kind, sources, scopeId);
    public IReadOnlyList<Obligation> ListObligations(string scopeId, Guid? sessionId = null, int offset = 0, int limit = 100)
        => ((INotesStore)inner).ListObligations(scopeId, sessionId, offset, limit);
    public void SaveObligation(Obligation obligation, int? expectedRevision = null) => ((INotesStore)inner).SaveObligation(obligation, expectedRevision);
}
