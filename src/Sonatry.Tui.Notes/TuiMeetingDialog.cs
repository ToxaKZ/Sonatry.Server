using System.Text.Json;
using Sonatry.Application;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiMeetingDialog(TuiHostContext shell, Guid id)
{
    private ITuiBackend Backend => shell.Backend;
    public async Task ShowAsync()
    {
        var first = await Backend.TranscriptAsync(id, limit: 50);
        using var dialog = new Dialog { Title = TuiWidgets.Safe(first.Session.Title), Width = Dim.Percent(95), Height = Dim.Percent(90), BorderStyle = LineStyle.Rounded };
        TuiTheme.Apply(dialog);
        var text = TuiWidgets.Text(); text.Y = 4; text.Height = Dim.Fill(2);
        var description = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1,
            Text = TuiNames.State(first.Session.State) + " · " + first.Session.CreatedAt.ToLocalTime().ToString("g") };
        TuiTheme.Apply(description, TuiTheme.Muted);
        text.Y = 3;
        var actions = TuiWidgets.Button("Действия", () => shell.Perform(async () =>
        {
            var hasNotes = Backend.GetCapability<INotesBackend>() is not null;
            var menu = new List<string> { "Текст встречи", "Экспорт", "Аудио", "Панели модулей" };
            if (hasNotes) menu.InsertRange(1, ["Заметки", "Подвести итог", "Посмотреть итог", "Черновик письма", "Цели", "Обязательства"]);
            if (!shell.MayUse("control")) menu.Remove("Подвести итог");
            if (hasNotes && first.Session.State == SessionState.Completed && shell.Registry.IsEnabled(TuiAnalysisPlugin.ModuleId))
                menu.Insert(4, "Предложения задач");
            var choice = TuiForms.Choose(shell.App!, "Запись встречи", menu);
            switch (choice)
            {
                case "Текст встречи": text.Text = TranscriptText(await DocumentAsync(first.Session)); break;
                case "Заметки": await NotesAsync(); break;
                case "Подвести итог": await AnalyzeAsync(); break;
                case "Посмотреть итог": text.Text = string.Join("\n", MeetingAnalysisPresenter.Lines(await Backend.RequireNotes().AnalysisAsync(id))); break;
                case "Предложения задач": await new TuiTaskProposalsDialog(shell, id).ShowAsync(); break;
                case "Экспорт": await ExportAsync(first.Session); break;
                case "Черновик письма": await DraftAsync(); break;
                case "Цели": await GoalsAsync(); break;
                case "Аудио": await AudioAsync(); break;
                case "Панели модулей": await TuiPanelDialog.ShowAsync(shell, new("session", id, Session: first.Session)); break;
                case "Обязательства": await new TuiObligationsDialog(shell).ShowAsync(); break;
            }
        }), Pos.AnchorEnd(17));
        dialog.Add(actions, description, text);
        dialog.AddButton(TuiWidgets.PlainButton("Закрыть"));
        text.Text = TranscriptText(await DocumentAsync(first.Session));
        await shell.RunDialogAsync(dialog);
    }
    private async Task<TranscriptDocument> DocumentAsync(SessionSnapshot session)
    {
        var segments = new List<TranscriptSegment>();
        var offset = 0;
        while (true)
        {
            var page = await Backend.TranscriptAsync(id, offset, 100);
            segments.AddRange(page.Segments);
            if (page.NextOffset is not { } next) break;
            offset = next;
        }
        return new(1, session, segments);
    }
    private static string TranscriptText(TranscriptDocument document) => TuiWidgets.Safe(string.Join("\n\n", document.Segments.Select(segment =>
        $"{TuiWidgets.Time(segment.Start)}  {TuiNames.Track(segment.TrackId)}\n{segment.Text}")));
    private async Task NotesAsync()
    {
        var snapshot = await Backend.RequireNotes().NotesSnapshotAsync(id);
        if (!shell.MayUse("control")) { TuiForms.Show(shell.App, "Заметки встречи", snapshot.Text); return; }
        var form = TuiForms.Edit(shell.App!, "Заметки встречи", [new("text", "Текст заметок", snapshot.Text, Multiline: true)]);
        if (form is not null) await Backend.RequireNotes().SetNotesAsync(id, form["text"], snapshot.Revision);
    }
    private async Task AnalyzeAsync()
    {
        var form = TuiForms.Edit(shell.App!, "Анализ всей встречи", [new("goals", "Цели по одной на строку. Текст будет передан настроенному LLM; внешний API может тарифицировать запрос.", Multiline: true)], "Запустить анализ");
        if (form is null) return;
        var job = await Backend.RequireNotes().StartAnalysisAsync(id, form["goals"].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        TuiForms.Show(shell.App!, "Анализ запущен", $"Задание {job.Id}\nСтатус: {job.Status}\nПрогресс и отмена доступны в разделе «Задания». Выход из подключённого TUI не останавливает работу host.");
    }
    private async Task ExportAsync(SessionSnapshot session)
    {
        var form = TuiForms.Edit(shell.App!, "Экспорт транскрипта",
            [new("format", "Формат", "Markdown", ["Markdown", "JSON", "SRT", "VTT"])], "Выбрать файл");
        if (form is null) return;
        var path = TuiForms.File(shell.App!, true, "Сохранить транскрипт");
        if (path is null) return;
        var document = await DocumentAsync(session);
        if (form["format"] == "JSON") await TranscriptExport.WriteJsonAsync(document, path);
        else await TranscriptExport.WriteTextAsync(document, form["format"].ToLowerInvariant(), path);
    }
    private async Task<(MeetingAnalysisContent Content, int Revision)> ContentAsync()
    {
        var artifact = (await Backend.RequireNotes().AnalysisAsync(id)).Artifact;
        var content = artifact.Content.Deserialize<MeetingAnalysisContent>()
            ?? throw new SonatryException("invalid_analysis", "Не удалось прочитать сохранённый итог.");
        return (content, artifact.Version);
    }
    private async Task DraftAsync()
    {
        var (content, revision) = await ContentAsync();
        if (!shell.MayUse("control")) { TuiForms.Show(shell.App, "Черновик письма", content.FollowUp); return; }
        var form = TuiForms.Edit(shell.App!, "Follow-up черновик", [new("text", "Черновик · изменения сохраняются при повторном анализе", content.FollowUp, Multiline: true)]);
        if (form is not null) await Backend.RequireNotes().EditDraftAsync(id, form["text"], revision);
    }
    private async Task GoalsAsync()
    {
        var (content, revision) = await ContentAsync();
        if (content.Goals.Count == 0) { TuiForms.Show(shell.App!, "Цели", "В сохранённом анализе нет целей."); return; }
        if (!shell.MayUse("control"))
        {
            TuiForms.Show(shell.App, "Цели", string.Join("\n", content.Goals.Select(goal => $"{goal.Goal} · {goal.Status}")));
            return;
        }
        var form = TuiForms.Edit(shell.App!, "Статус цели", [new("goal", "Цель", content.Goals[0].Goal, content.Goals.Select(goal => goal.Goal).ToArray()),
            new("status", "Статус", "unknown", ["unknown", "discussed", "addressed"])]);
        if (form is not null) await Backend.RequireNotes().EditGoalAsync(id, form["goal"], form["status"], revision);
    }
    private async Task AudioAsync()
    {
        var tracks = await Backend.AudioTracksAsync(id);
        if (tracks.Count == 0) { TuiForms.Show(shell.App!, "Аудио", "Исходное аудио не сохранялось."); return; }
        var form = TuiForms.Edit(shell.App!, "Скачать аудио", [new("track", "Дорожка", tracks[0], tracks)], "Выбрать файл");
        if (form is null) return;
        var path = TuiForms.File(shell.App!, true, "Сохранить WAV на этот компьютер");
        if (path is not null) await Backend.DownloadAudioAsync(id, form["track"], path);
    }
}
