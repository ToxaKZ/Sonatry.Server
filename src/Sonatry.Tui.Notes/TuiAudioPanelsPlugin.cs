using Sonatry.Presentation;

namespace Sonatry.Tui;

public sealed class TuiAudioPanelsPlugin : ITuiPlugin
{
    private Guid? sessionId;
    private IReadOnlyList<PanelSnapshot> panels = [];
    private DateTimeOffset nextRead;
    public string Id => "module-panels";
    public string Title => "Панели обработки и аудиосигнал";
    public IReadOnlyList<TuiTabContribution> Tabs { get; }
    public IReadOnlyList<TuiInspectorContribution> InspectorSections { get; }
    public IReadOnlyList<TuiActionContribution> Actions { get; } = [new("module-panel-actions", "Открыть панели и действия обработки",
        context => TuiPanelDialog.ShowAsync(context, new("session", context.SessionId, Session: context.Session)),
        CanExecute: context => context.Session is not null)];

    public TuiAudioPanelsPlugin()
    {
        Tabs = [new("panels", "Панели", context => new TuiNotesTextPage(context, () => Task.FromResult(Render(context, false))),
            context => context.Session is not null, Order: 30)];
        InspectorSections = [new("signal", "Аудиосигнал", context => new TuiNotesTextPage(context, () => Task.FromResult(Render(context, true))),
            context => sessionId == context.SessionId && HasSignal(), Order: 30, Height: 10)];
    }

    public Task RefreshAsync(TuiHostContext context) => RefreshAsync(context, default);
    public async Task RefreshAsync(TuiHostContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context.SessionId is not { } id) { panels = []; return; }
        if (sessionId != id) { sessionId = id; panels = []; nextRead = default; }
        if (DateTimeOffset.UtcNow < nextRead) return;
        nextRead = DateTimeOffset.UtcNow.AddSeconds(2);
        var current = await context.Backend.PanelsAsync(new("session", id, Session: context.Session), token);
        token.ThrowIfCancellationRequested();
        if (context.SessionId == id) panels = current;
    }

    private bool HasSignal() => panels.Any(panel => panel.Content?.Blocks.Any(block => block.Series?.Any(series => series.Points.Count > 0) == true) == true);
    private string Render(TuiHostContext context, bool chartsOnly)
    {
        if (context.SessionId != sessionId) return "Ожидаем данные модулей…";
        var available = chartsOnly ? panels.Where(panel => panel.Content?.Blocks.Any(block => block.Series?.Any(series => series.Points.Count > 0) == true) == true) : panels;
        var text = string.Join("\n\n", available.Select(panel => string.Join('\n', TerminalPanelRenderer.Render(panel, chartsOnly ? 30 : 90))));
        return text.Length == 0 ? "У этой записи пока нет данных панелей." : text;
    }
}
