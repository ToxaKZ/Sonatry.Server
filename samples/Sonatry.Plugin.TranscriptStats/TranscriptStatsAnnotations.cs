using Sonatry.Presentation;

namespace Sonatry.Samples;

internal sealed class TranscriptStatsAnnotations(TranscriptStatsQuery query) : IPanelProvider
{
    public PanelDefinition Definition { get; } = new(query.Id + ".words", "Число слов", Region: "annotation", Order: 40);

    public ValueTask<PanelContent> ReadAsync(PanelContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var segments = context.SessionId is { } id ? query.ReadSources(id, context.Sources) : [];
        return ValueTask.FromResult(new PanelContent([])
        {
            Annotations = segments.Select(segment => new SegmentAnnotation(new(segment.SegmentId, segment.Revision),
                $"Слов в реплике: {segment.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length}")).ToArray()
        });
    }
}
