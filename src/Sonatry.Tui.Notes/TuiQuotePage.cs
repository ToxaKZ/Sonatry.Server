using Terminal.Gui.ViewBase;

namespace Sonatry.Tui;

public sealed class TuiQuotePage : TuiPage
{
    private readonly TuiTextView quote = TuiWidgets.Text();

    public TuiQuotePage(TuiHostContext context) : base(context)
    {
        quote.Height = Dim.Fill(1);
        var save = TuiWidgets.Button("В заметки", () => Context.Perform(() => TuiNotesActions.QuoteAsync(Context)));
        save.Y = Pos.AnchorEnd(1);
        Add(quote, save);
    }

    public override Task RefreshAsync()
    {
        var value = TuiWidgets.Safe(Context.SelectedSegment?.Text ?? "Выберите реплику в тексте.");
        if (quote.Text != value) quote.Text = value;
        return Task.CompletedTask;
    }
}
