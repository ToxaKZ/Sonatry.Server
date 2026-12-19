using System.Collections.ObjectModel;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiTranscriptPage : TuiPage
{
    private readonly ListView transcript = new() { X = 1, Y = 1, Width = Dim.Fill(1), Height = Dim.Fill(1), KeystrokeNavigator = null };
    private readonly CheckBox follow = new() { X = 1, Y = Pos.AnchorEnd(1), Text = "Автопрокрутка" };
    private IReadOnlyList<TuiTranscriptRow> rows = [];
    private bool rendering;
    private Guid? previousSelection;
    public override bool Live => true;

    public TuiTranscriptPage(TuiHostContext context) : base(context)
    {
        var latest = TuiWidgets.Button("К последней реплике", () => { Context.SelectSegment(null); Context.FollowTail = true; transcript.MoveEnd(); Context.Refresh(true); }, Pos.Right(follow) + 1);
        latest.Y = Pos.Top(follow);
        Add(transcript, follow, latest);
        follow.Value = context.FollowTail ? CheckState.Checked : CheckState.UnChecked;
        follow.ValueChanged += (_, _) => { if (!rendering) { if (follow.Value == CheckState.Checked) Context.SelectSegment(null); Context.FollowTail = follow.Value == CheckState.Checked; Context.Refresh(true); } };
        transcript.ValueChanged += (_, _) =>
        {
            if (rendering) return;
            Context.FollowTail = false;
            Context.SelectSegment(rows.ElementAtOrDefault(transcript.Value ?? -1)?.SegmentId);
        };
        transcript.KeyDown += (_, key) =>
        {
            if (key == Key.Home.WithCtrl)
            {
                Context.NavigateTranscript(0); key.Handled = true; return;
            }
            var beforeWindow = Context.SegmentOffset > 0 &&
                (key == Key.PageUp && transcript.Viewport.Y == 0 || key == Key.CursorUp && transcript.Value is <= 0);
            var afterWindow = Context.Session is { } session && Context.SegmentOffset + Context.Segments.Count < session.SegmentCount &&
                (key == Key.PageDown && transcript.Viewport.Bottom >= rows.Count || key == Key.CursorDown && transcript.Value >= rows.Count - 1);
            if (beforeWindow || afterWindow)
            {
                Context.NavigateTranscript(beforeWindow ? Math.Max(0, Context.SegmentOffset - 80) : Context.SegmentOffset + 80);
                key.Handled = true; return;
            }
            if (key == Key.J || key == Key.K)
            {
                Context.FollowTail = false; Context.SelectRelativeSegment(key == Key.J ? 1 : -1); key.Handled = true;
            }
            if (key == Key.Esc) { Context.SelectSegment(null); key.Handled = true; }
            if (key == Key.PageUp || key == Key.CursorUp || key == Key.PageDown || key == Key.CursorDown) Context.FollowTail = false;
        };
        transcript.RowRender += (_, args) =>
        {
            var row = rows.ElementAtOrDefault(args.Row);
            var scheme = row?.Scheme ?? TuiTheme.Base;
            args.RowAttribute = row?.SegmentId is { } id && id == Context.SelectedSegment?.SegmentId
                ? scheme.Focus : scheme.Normal;
        };
    }
    public override Task RefreshAsync()
    {
        var width = Math.Max(8, Viewport.Width - 5);
        var next = new List<TuiTranscriptRow>();
        foreach (var segment in Context.Segments)
        {
            var prefix = Context.SelectedSegment?.SegmentId == segment.SegmentId ? "│ " : "  ";
            next.Add(new(segment.SegmentId, prefix + $"{TuiNames.Position(segment.Start)}  {TuiNames.Track(segment.TrackId)}{(segment.IsFinal ? "" : " · промежуточный текст")}", TuiTheme.Muted));
            next.AddRange(TuiTranscriptFormatting.Wrap(segment.Text, width).Select(line => new TuiTranscriptRow(segment.SegmentId, prefix + line)));
            foreach (var annotation in Context.Registry.Annotate(Context, segment))
                next.AddRange(TuiTranscriptFormatting.Wrap(annotation, Math.Max(8, width - 2))
                    .Select(line => new TuiTranscriptRow(segment.SegmentId, prefix + "  " + line, TuiTheme.Purple)));
            next.Add(new(segment.SegmentId, prefix));
        }
        if (next.Count == 0) next.Add(new(null, Context.Session is null ? "Выберите встречу слева или начните новую запись." :
            TuiNotesActions.Active(Context) ? "Ожидаем первую распознанную реплику…" : "В этой записи нет распознанной речи."));
        var changedRows = !rows.SequenceEqual(next);
        rendering = true;
        var changed = changedRows || Context.SelectedSegment?.SegmentId != previousSelection;
        if (changedRows)
        {
            var viewport = transcript.Viewport;
            var top = TopAfterUpdate(viewport.Y, next);
            rows = next;
            transcript.SetSource(new ObservableCollection<string>(rows.Select(row => row.Text)));
            if (Context.FollowTail) transcript.MoveEnd();
            else transcript.Viewport = viewport with { Y = top };
        }
        var selected = Context.SelectedSegment?.SegmentId;
        if (selected is not null && rows.ElementAtOrDefault(transcript.Value ?? -1)?.SegmentId != selected)
        {
            var index = rows.ToList().FindIndex(row => row.SegmentId == selected);
            if (index >= 0) { transcript.Value = index; transcript.EnsureSelectedItemVisible(); }
        }
        follow.Value = Context.FollowTail ? CheckState.Checked : CheckState.UnChecked;
        rendering = false;
        previousSelection = selected;
        if (changed) transcript.SetNeedsDraw();
        return Task.CompletedTask;
    }

    private int TopAfterUpdate(int top, List<TuiTranscriptRow> next)
    {
        if (rows.ElementAtOrDefault(top)?.SegmentId is not { } segmentId) return top;
        var rowWithinSegment = 0;
        while (top - rowWithinSegment > 0 && rows[top - rowWithinSegment - 1].SegmentId == segmentId)
            rowWithinSegment++;

        var first = next.FindIndex(row => row.SegmentId == segmentId);
        if (first < 0) return 0;
        var last = next.FindLastIndex(row => row.SegmentId == segmentId);
        return Math.Min(first + rowWithinSegment, last);
    }
}
