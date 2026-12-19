using Sonatry.Notes;

namespace Sonatry.Tests;

internal sealed class ThrowingNotesObserver : IMeetingAnalysisObserver
{
    public void AnalysisSaved(DerivedArtifact artifact) => throw new InvalidOperationException("Private transcript and credential must not appear in diagnostics.");
}
