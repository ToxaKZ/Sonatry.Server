using Sonatry.Notes;

namespace Sonatry.Tests;

public sealed class ExternalNotesObserver : IMeetingAnalysisObserver
{
    public Guid? LastArtifactId { get; private set; }

    public void AnalysisSaved(DerivedArtifact artifact) => LastArtifactId = artifact.Id;
}
