namespace Sonatry.Tui;

public sealed class TuiTranslationPlugin : ITuiPlugin
{
    private Guid? sessionId;
    private IReadOnlyList<SegmentProcessingResult> results = [];
    private string? window;
    private DateTimeOffset nextRead;
    public string Id => "translation";
    public string Title => "Перевод реплик";
    public bool IsAvailable(TuiHostContext context) => context.Backend.GetCapability<ISegmentArtifactsBackend>() is not null;
    public IReadOnlyList<TuiTabContribution> Tabs { get; }
    public IReadOnlyList<TuiAnnotationContribution> Annotations { get; }
    public IReadOnlyList<TuiInspectorContribution> InspectorSections { get; }
    public IReadOnlyList<TuiStatusContribution> Statuses { get; }

    public TuiTranslationPlugin()
    {
        Tabs = [new("translation", "Перевод", context => new TuiNotesTextPage(context, () => Task.FromResult(Document(context))),
            context => context.Session?.Profile.Postprocessors?.Count > 0, Order: 10)];
        Annotations = [new("translation-inline", (context, segment) => Find(context, segment) is { } result ? "Перевод: " + result.Text : null)];
        InspectorSections = [new("translation-selected", "Перевод реплики", context => new TuiNotesTextPage(context,
            () => Task.FromResult(context.SelectedSegment is { } segment && Find(context, segment) is { } result ? result.Text : "Для этой версии реплики перевод ещё не сохранён.")),
            context => context.SelectedSegment is not null && Find(context, context.SelectedSegment) is not null, Order: 10, Height: 9)];
        Statuses = [new("translation-count", context => results.Count > 0 && sessionId == context.SessionId ? $"Переведено {results.Count} реплик" : null)];
    }

    public Task RefreshAsync(TuiHostContext context) => RefreshAsync(context, default);
    public async Task RefreshAsync(TuiHostContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context.SessionId is not { } id || context.Backend.GetCapability<ISegmentArtifactsBackend>() is not { } backend)
        { results = []; return; }
        var segments = context.Segments.ToArray();
        var sources = segments.Select(segment => new SourceReference(segment.SegmentId, segment.Revision)).ToArray();
        var key = id + ":" + string.Join(',', sources.Select(source => source.SegmentId + ":" + source.Revision));
        if (window != key) { sessionId = id; window = key; results = []; nextRead = default; }
        if (sources.Length == 0 || DateTimeOffset.UtcNow < nextRead) return;
        nextRead = DateTimeOffset.UtcNow.AddSeconds(2);
        var artifacts = new List<DerivedArtifact>();
        foreach (var processor in context.Session!.Profile.Postprocessors ?? [])
        {
            artifacts.AddRange(await backend.ArtifactsForSourcesAsync(id, processor, sources, token));
            token.ThrowIfCancellationRequested();
            if (context.SessionId != id || window != key) return;
        }
        results = TuiSegmentResults.Current(artifacts, id, segments, "translation");
    }

    private SegmentProcessingResult? Find(TuiHostContext context, TranscriptSegment segment)
        => sessionId == context.SessionId && segment.SessionId == sessionId
            ? results.FirstOrDefault(result => result.Source.SegmentId == segment.SegmentId && result.Source.Revision == segment.Revision) : null;

    private string Document(TuiHostContext context)
    {
        if (context.Session is null) return "Выберите встречу.";
        if (context.Session.Profile.Postprocessors?.Count is not > 0)
            return "В профиле этой записи нет постобработки реплик. Перевод подключается отдельным модулем через настройки профиля.";
        var lines = new List<string>();
        foreach (var segment in context.Segments)
        {
            var translation = Find(context, segment);
            if (translation is null) continue;
            lines.Add($"{TuiNames.Position(segment.Start)} · {TuiNames.Track(segment.TrackId)}\n{segment.Text}\n\nПеревод\n{translation.Text}");
        }
        return lines.Count == 0 ? "Сохранённых переводов текущих реплик пока нет. Исходный текст доступен на вкладке «Текст»." :
            "Машинный перевод · проверьте по исходному тексту.\n\n" + string.Join("\n\n", lines);
    }
}
