namespace Sonatry.Tui;

public static class TuiNotesActions
{
    public static bool Active(TuiHostContext context) => context.Session?.State is SessionState.Starting or SessionState.Running or SessionState.Stopping;
    public static string RecordingLabel(TuiHostContext context) => Active(context)
        ? context.Session!.Tracks.Count > 0 && context.Session.Tracks.All(track => track.Id == "file") ? "Прервать распознавание" : "Остановить"
        : "Начать запись";
    public static async Task RecordAsync(TuiHostContext context)
    {
        if (Active(context) && context.Session is { } session)
        {
            if (session.Tracks.Count > 0 && session.Tracks.All(track => track.Id == "file"))
            {
                if (!TuiForms.Confirm(context.App, "Прервать распознавание", "Прервать выбранную сессию без обработки остатка речи?")) return;
                await context.Backend.CancelAsync(session.Id);
            }
            else await context.Backend.StopAsync(session.Id);
            context.Refresh();
        }
        else context.Show(new TuiCapturePage(context));
    }
    public static async Task ImportAsync(TuiHostContext context)
    {
        var path = TuiForms.File(context.App, false, "Открыть WAV-файл");
        if (path is null) return;
        var capabilities = context.Capabilities ?? await context.Backend.CapabilitiesAsync();
        var form = TuiForms.Edit(context.App, "Распознать аудиофайл", [new("title", "Название встречи", Path.GetFileNameWithoutExtension(path)),
            new("profile", "Профиль обработки", capabilities.ActiveProfile, capabilities.Profiles.Keys.ToArray()),
            new("audio", "Сохранить копию аудио", "Нет", ["Нет", "Да"])], "Распознать");
        if (form is null) return;
        context.SetStatus("Распознаём аудиофайл…");
        var session = await context.Backend.StartFileAsync(path, form["profile"], form["title"], form["audio"] == "Да");
        context.SelectSession(session.Id); context.SelectTab("transcript");
    }
    public static async Task ReloadAsync(TuiHostContext context) { await context.Backend.ReloadAsync(); context.Refresh(); }
    public static async Task CancelAsync(TuiHostContext context)
    {
        if (context.SessionId is not { } id) return;
        if (TuiForms.Confirm(context.App, "Прервать запись", "Прервать сессию без обработки остатка речи?")) await context.Backend.CancelAsync(id);
        context.Refresh();
    }
    public static async Task QuoteAsync(TuiHostContext context)
    {
        if (context.SelectedSegment is not { } segment || context.SessionId != segment.SessionId) return;
        var quote = $"[{TuiNames.Position(segment.Start)} · {TuiNames.Track(segment.TrackId)}] {segment.Text}";
        var snapshot = await context.Backend.RequireNotes().NotesSnapshotAsync(segment.SessionId);
        if (!snapshot.Text.Contains(quote, StringComparison.Ordinal))
            await context.Backend.RequireNotes().SetNotesAsync(segment.SessionId, snapshot.Text.Length == 0 ? quote : snapshot.Text + "\n\n" + quote, snapshot.Revision);
        context.SetStatus("Реплика добавлена в заметки");
    }
    public static async Task AnalyzeAsync(TuiHostContext context)
    {
        if (context.SessionId is not { } id) return;
        var form = TuiForms.Edit(context.App, "Анализ всей встречи", [new("goals", "Цели по одной на строку. Текст будет передан настроенному LLM; внешний API может тарифицировать запрос.", Multiline: true)], "Запустить анализ");
        if (form is null) return;
        var job = await context.Backend.RequireNotes().StartAnalysisAsync(id, form["goals"].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        context.SetStatus("Анализ запущен · " + job.Status);
    }
}
