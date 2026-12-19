namespace Sonatry.Tui;

public sealed class TuiAnalysisPlugin : ITuiPlugin
{
    internal const string ModuleId = "meeting-notes";
    public string Id => ModuleId;
    public string Title => "Заметки и итог встречи";
    public bool IsAvailable(TuiHostContext context) => context.Backend.GetCapability<INotesBackend>() is not null;
    public IReadOnlyList<TuiTabContribution> Tabs { get; } = [new("summary", "Итог", SummaryPage,
        context => context.Session is not null, Order: 20)];
    public IReadOnlyList<TuiInspectorContribution> InspectorSections { get; } = [new("quote", "Выбранная реплика", context => new TuiQuotePage(context),
        context => context.SelectedSegment is not null && context.MayUse("control"), Order: 20, Height: 8)];
    public IReadOnlyList<TuiActionContribution> Actions { get; } = [
        new("quote-to-notes", "Добавить выбранную реплику в заметки", TuiNotesActions.QuoteAsync,
            CanExecute: context => context.SelectedSegment is not null, RequiredPermissions: ["control"]),
        new("analyze-meeting", "Подвести итог встречи", TuiNotesActions.AnalyzeAsync,
            CanExecute: context => context.Session is not null, RequiredPermissions: ["control"]),
        new("review-tasks", "Предложения задач", ReviewTasksAsync,
            CanExecute: context => context.Session?.State == SessionState.Completed)];

    private static TuiPage SummaryPage(TuiHostContext context) => new TuiNotesTextPage(context, () => ReadAsync(context),
        TuiWidgets.Button("Предложения задач", () => context.Perform(() => ReviewTasksAsync(context))));

    private static Task ReviewTasksAsync(TuiHostContext context) => context.SessionId is { } id
        ? new TuiTaskProposalsDialog(context, id).ShowAsync()
        : Task.CompletedTask;

    private static async Task<string> ReadAsync(TuiHostContext context)
    {
        if (context.SessionId is not { } id) return "Выберите встречу.";
        var notes = await context.Backend.RequireNotes().NotesAsync(id);
        var text = notes.Length == 0 ? "Заметки пока не добавлены." : "Заметки\n\n" + notes;
        try
        {
            var analysis = await context.Backend.RequireNotes().AnalysisAsync(id);
            return text + "\n\n" + string.Join('\n', MeetingAnalysisPresenter.Lines(analysis));
        }
        catch (SonatryException error) when (error.Code == "not_found")
        {
            return text + "\n\nСохранённого итога пока нет. Запустить анализ можно через «Команды → Подвести итог встречи».";
        }
    }
}
