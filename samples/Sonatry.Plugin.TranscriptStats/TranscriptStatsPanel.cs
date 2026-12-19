using Sonatry.Presentation;

namespace Sonatry.Samples;

internal sealed class TranscriptStatsPanel(TranscriptStatsQuery query) : IPanelProvider
{
    public PanelDefinition Definition { get; } = new(query.Id, "Статистика", Region: "tab", Order: 40)
    { CommandTitle = "Показать статистику транскрипта" };

    public ValueTask<PanelContent> ReadAsync(PanelContext context, CancellationToken cancellationToken)
    {
        if (context.SessionId is not { } sessionId)
            return ValueTask.FromResult(new PanelContent([new("text", "Выберите встречу.")]));

        cancellationToken.ThrowIfCancellationRequested();
        var stats = query.Read(sessionId);
        return ValueTask.FromResult(new PanelContent(
        [
            new("text", $"Реплик от {stats.MinimumWords} слов: {stats.SegmentCount}"),
            new("text", $"Слов в этих репликах: {stats.WordCount}")
        ]));
    }
}
