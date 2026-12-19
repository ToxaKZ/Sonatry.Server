using System.Text.Json;
using Sonatry.Api;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiJobsPage : TuiPage
{
    private readonly TableView table = TuiWidgets.Table("Задание", "Статус", "Сессия", "Создано");
    private readonly Label details = new() { X = 1, Y = Pos.AnchorEnd(4), Width = Dim.Fill(1), Height = 3 };
    private IReadOnlyList<JobSnapshot> jobs = [];
    private string previous = "";
    public override bool Live => true;
    public TuiJobsPage(TuiHostContext shell) : base(shell)
    {
        var frame = TuiWidgets.Frame("Анализ встреч · задания на host", 2); frame.Height = Dim.Fill(4); frame.Add(table); Add(frame, details);
        var refresh = TuiWidgets.Button("Обновить", () => Context.Refresh());
        var cancel = TuiWidgets.Button("Отменить задание", () => Context.Perform(async () =>
        {
            if (Selected is { } job && TuiForms.Confirm(Context.App, "Отменить задание", "Прервать выбранное задание?"))
            { await Backend.CancelJobAsync(job.Id); await RefreshAsync(); }
        }), Pos.Right(refresh));
        var result = TuiWidgets.Button("Итог встречи", () => Context.Perform(async () => { if (Selected is { } job) await new TuiMeetingDialog(Context, job.SessionId).ShowAsync(); }), Pos.Right(cancel));
        Add(refresh, cancel, result);
        table.ValueChanged += (_, _) => ShowDetails();
    }
    private JobSnapshot? Selected => jobs.ElementAtOrDefault(table.Value?.SelectedCell.Y ?? -1);
    private void ShowDetails() => details.Text = Selected is { } job ? TuiWidgets.Safe($"{job.Id}\nСессия {job.SessionId} · {job.Kind}\n{job.Error?.Message}") : "Заданий пока нет. Анализ запускается из выбранной записи в архиве.";
    public override async Task RefreshAsync()
    {
        var current = await Backend.JobsAsync();
        if (Detached) return;
        var fingerprint = JsonSerializer.Serialize(current);
        if (fingerprint == previous) return;
        previous = fingerprint;
        var selectedId = Selected?.Id;
        jobs = current;
        TuiWidgets.SetRows(table, ["Задание", "Статус", "Сессия", "Создано"], current.Select(job => new[]
        { TuiWidgets.Short(job.Id), job.Status, TuiWidgets.Short(job.SessionId), job.CreatedAt.ToLocalTime().ToString("g") }));
        var selectedIndex = current.ToList().FindIndex(job => job.Id == selectedId);
        if (selectedIndex >= 0) table.SetSelection(0, selectedIndex, false);
        ShowDetails();
    }
}
