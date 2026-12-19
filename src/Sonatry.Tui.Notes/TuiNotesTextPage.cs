using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiNotesTextPage : TuiPage
{
    private readonly TuiTextView text = TuiWidgets.Text();
    private readonly Func<Task<string>> read;
    public override bool Live => true;

    public TuiNotesTextPage(TuiHostContext context, Func<Task<string>> read) : this(context, read, null) { }

    internal TuiNotesTextPage(TuiHostContext context, Func<Task<string>> read, Button? action) : base(context)
    {
        this.read = read;
        if (action is not null)
        {
            text.Y = 2;
            Add(action);
        }
        Add(text);
    }

    public override async Task RefreshAsync()
    {
        var sessionId = Context.SessionId;
        var selectedId = Context.SelectedSegment?.SegmentId;
        var selectedRevision = Context.SelectedSegment?.Revision;
        var value = TuiWidgets.Safe(await read());
        if (Detached || Context.SessionId != sessionId || Context.SelectedSegment?.SegmentId != selectedId ||
            Context.SelectedSegment?.Revision != selectedRevision || text.Text == value) return;
        var viewport = text.Viewport;
        text.Text = value;
        text.Viewport = viewport;
    }
}
