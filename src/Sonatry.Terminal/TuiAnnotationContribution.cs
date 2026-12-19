namespace Sonatry.Tui;

public sealed record TuiAnnotationContribution(string Id, Func<TuiHostContext, TranscriptSegment, string?> Read,
    Func<TuiHostContext, bool>? IsAvailable = null, int Order = 0);
