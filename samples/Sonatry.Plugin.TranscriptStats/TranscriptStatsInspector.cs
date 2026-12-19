using Sonatry.Presentation;

namespace Sonatry.Samples;

internal sealed class TranscriptStatsInspector(TranscriptStatsQuery query) : IPanelProvider
{
    public PanelDefinition Definition { get; } = new(query.Id + ".selected", "Длина реплики", Region: "inspector", Order: 40);

    public ValueTask<PanelContent> ReadAsync(PanelContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var segment = context.SessionId is { } id && context.SelectedSource is { } source
            ? query.ReadSources(id, [source]).SingleOrDefault() : null;
        var text = segment is null ? "Выберите реплику." : $"Слов: {segment.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length}\nСимволов: {segment.Text.Length}";
        return ValueTask.FromResult(new PanelContent([new("text", text)]));
    }
}
