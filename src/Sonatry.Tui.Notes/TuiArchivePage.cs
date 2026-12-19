using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiArchivePage : TuiPage
{
    private readonly TextField query = new() { X = 1, Y = 0, Width = 26 };
    private readonly TableView table = TuiWidgets.Table("Встреча", "Статус / таймкод", "Дата / найденная реплика");
    private IReadOnlyList<SessionSnapshot> meetings = [];
    private IReadOnlyList<SearchHit> hits = [];
    private int offset;
    private string loadedQuery = "";
    private readonly Label detail = new() { X = 1, Y = Pos.AnchorEnd(3), Width = Dim.Fill(1), Height = 2 };
    private readonly Button remove;

    public TuiArchivePage(TuiHostContext shell) : base(shell)
    {
        Title = "История";
        query.Text = "";
        var search = TuiWidgets.Button("Поиск", () => { offset = 0; Context.Refresh(); }, Pos.Right(query) + 1);
        var open = TuiWidgets.Button("Открыть", () => Context.Perform(OpenAsync), Pos.Right(search), primary: true);
        var previous = TuiWidgets.Button("←", () => { offset = Math.Max(0, offset - 30); Context.Refresh(); }, Pos.Right(open));
        var next = TuiWidgets.Button("→", () => { if (meetings.Count == 30 || hits.Count == 30) offset += 30; Context.Refresh(); }, Pos.Right(previous));
        remove = TuiWidgets.Button("Удалить", () => Context.Perform(DeleteAsync), Pos.Right(next));
        remove.Enabled = false;
        remove.Visible = Context.MayUse("control");
        var frame = TuiWidgets.Frame("Архив · Enter / двойной клик — открыть", 2); frame.Height = Dim.Fill(3); frame.Add(table);
        Add(query, search, open, previous, next, remove, frame, detail);
        query.Accepted += (_, _) => { offset = 0; Context.Refresh(); };
        table.Accepted += (_, _) => Context.Perform(OpenAsync);
        table.ValueChanged += (_, _) => RenderDetail();
    }
    private Guid? Selected => loadedQuery.Length == 0 ? meetings.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1)?.Id
        : hits.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1)?.SessionId;
    public override async Task RefreshAsync()
    {
        var text = query.Text.Trim();
        var currentMeetings = text.Length == 0 ? await Backend.ArchiveAsync(offset, 30) : [];
        var currentHits = text.Length > 0 ? await Backend.SearchAsync(text, offset, 30) : [];
        if (Detached || query.Text.Trim() != text) return;
        loadedQuery = text;
        meetings = currentMeetings; hits = currentHits;
        TuiWidgets.SetRows(table, ["Встреча", "Статус / таймкод", "Дата / найденная реплика"], text.Length == 0
            ? meetings.Select(item => new[] { item.Title, item.State.ToString(), item.CreatedAt.ToLocalTime().ToString("g") })
            : hits.Select(item => new[] { item.Title, TuiWidgets.Time(item.Start), item.Text }));
        RenderDetail();
    }
    private void RenderDetail()
    {
        remove.Enabled = Selected is not null && Context.MayUse("control");
        detail.Text = Selected is not null ? "Открыть запись: текст встречи, заметки, итог и экспорт."
            : "Записей не найдено. Введите слова для поиска по транскриптам или очистите поле, чтобы показать весь архив.";
    }

    private async Task DeleteAsync()
    {
        if (Selected is not { } id || !Context.MayUse("control")) return;
        var row = table.Value?.SelectedCell.Y ?? -1;
        var title = loadedQuery.Length == 0 ? meetings.ElementAtOrDefault(row)?.Title : hits.ElementAtOrDefault(row)?.Title;
        if (!TuiForms.Confirm(Context.App, "Удалить запись", $"Удалить встречу «{title ?? id.ToString()}» и её данные из архива?")) return;
        await Backend.DeleteMeetingAsync(id);
        Context.ForgetSession(id);
        await RefreshAsync();
    }
    private async Task OpenAsync()
    {
        if (Selected is not { } id) return;
        Context.SelectSession(id);
        await new TuiMeetingDialog(Context, id).ShowAsync();
    }
}
