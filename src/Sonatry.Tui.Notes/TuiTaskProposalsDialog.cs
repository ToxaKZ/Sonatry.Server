using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiTaskProposalsDialog(TuiHostContext shell, Guid sessionId)
{
    public async Task ShowAsync()
    {
        const string title = "Предложения задач";
        while (true)
        {
            var proposals = await ReadAsync();
            if (proposals.Length == 0)
            {
                TuiForms.Show(shell.App, title, "Для этой встречи ещё нет предложений. Они появятся после анализа, если в итоге есть задачи.");
                return;
            }
            var labels = proposals.Select(item => TuiWidgets.Safe($"{Status(item.Status)} · {item.Text}")).ToArray();
            if (TuiForms.ChooseIndex(shell.App, title, labels, search: labels.Length > 8) is not { } index)
                return;
            await ShowProposalAsync(proposals[index]);
        }
    }

    private async Task<Obligation[]> ReadAsync()
    {
        const int pageSize = 100;
        var proposals = new List<Obligation>();
        for (var offset = 0; ; offset += pageSize)
        {
            var page = await shell.Backend.RequireNotes().TaskProposalsAsync(sessionId, offset, pageSize);
            proposals.AddRange(page);
            if (page.Count < pageSize)
                return proposals.Where(item => item.Status != "superseded").OrderBy(item => item.Status != "proposed")
                    .ThenBy(item => item.Text, StringComparer.CurrentCulture).ToArray();
        }
    }

    private async Task ShowProposalAsync(Obligation proposal)
    {
        var sources = await ReadSourcesAsync(proposal.Sources);
        var missing = proposal.Sources.Distinct().Count() - sources.Count;
        using var dialog = new Dialog
        {
            Title = "Проверка задачи", Width = Dim.Percent(92), Height = Dim.Percent(85), BorderStyle = LineStyle.Rounded
        };
        TuiTheme.Apply(dialog);
        var body = TuiWidgets.Text();
        body.X = 1;
        body.Y = 2;
        body.Width = Dim.Fill(1);
        body.Height = Dim.Fill(2);
        var sourcesButton = TuiWidgets.Button("Исходные реплики", () => OpenSource(sources));
        sourcesButton.Enabled = sources.Count > 0;
        string? decision = null;
        var canDecide = shell.MayUse("control") && proposal.Status == "proposed";
        var accept = TuiWidgets.Button("Принять", () => Decide("accepted"), Pos.Right(sourcesButton) + 1, primary: true);
        var reject = TuiWidgets.Button("Отклонить", () => Decide("rejected"), Pos.Right(accept) + 1);
        accept.Visible = reject.Visible = canDecide;
        accept.Enabled = missing == 0 && sources.Count > 0;
        dialog.Add(sourcesButton, accept, reject, body);
        dialog.AddButton(TuiWidgets.PlainButton("Закрыть"));
        var evidence = sources.Count == 0 ? "" : "Исходные реплики\n\n" + string.Join("\n\n", sources.Select(SourceText));
        if (missing > 0)
            evidence = $"Недоступны исходные версии реплик ({missing} из {proposal.Sources.Distinct().Count()}).\n\n{evidence}";
        else if (sources.Count == 0)
            evidence = "У задачи нет ссылок на исходные реплики.";
        body.Text = TuiWidgets.Safe($"{proposal.Text}\n\nСтатус · {Status(proposal.Status)}" +
            $"\nИсполнитель · {proposal.Owner ?? "не указан"}\nСрок · {proposal.Due ?? "не указан"}\n\n{evidence}");
        await shell.RunDialogAsync(dialog);
        if (decision is not null)
            await shell.Backend.RequireNotes().ReviewTaskProposalAsync(sessionId, proposal.Id, new(proposal.Revision, decision));

        void Decide(string value)
        {
            decision = value;
            shell.App.RequestStop(dialog);
        }
    }

    private async Task<IReadOnlyList<TranscriptSegment>> ReadSourcesAsync(IReadOnlyList<SourceReference> references)
    {
        var remaining = references.ToHashSet();
        var sources = new List<TranscriptSegment>();
        var offset = 0;
        while (remaining.Count > 0)
        {
            var page = await shell.Backend.TranscriptAsync(sessionId, offset);
            foreach (var segment in page.Segments)
                if (segment.IsFinal && remaining.Remove(new(segment.SegmentId, segment.Revision)))
                    sources.Add(segment);
            if (page.NextOffset is not { } next) break;
            offset = next;
        }
        return sources;
    }

    private void OpenSource(IReadOnlyList<TranscriptSegment> sources)
    {
        var index = sources.Count == 1 ? 0 : TuiForms.ChooseIndex(shell.App, "Исходные реплики",
            sources.Select(source => $"{TuiWidgets.Time(source.Start)} · {TuiNames.Track(source.TrackId)}").ToArray());
        if (index is { } selected)
            TuiForms.Show(shell.App, $"Реплика · {TuiWidgets.Time(sources[selected].Start)}", SourceText(sources[selected]));
    }

    private static string SourceText(TranscriptSegment source)
        => $"{TuiWidgets.Time(source.Start)} – {TuiWidgets.Time(source.End)} · {TuiNames.Track(source.TrackId)}\n{source.Text}";

    internal static string Status(string status) => status switch
    {
        "proposed" => "На проверке",
        "confirmed" => "Принято",
        "rejected" => "Отклонено",
        "completed" => "Выполнено",
        "canceled" => "Отменено",
        "superseded" => "Нет в текущем итоге",
        _ => status
    };
}
