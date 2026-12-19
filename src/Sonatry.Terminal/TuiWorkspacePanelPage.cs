using Terminal.Gui.Views;
using Sonatry.Presentation;

namespace Sonatry.Tui;

public sealed class TuiWorkspacePanelPage : TuiPage
{
    private readonly TuiTextView text = TuiWidgets.Text();
    private readonly Button actions;
    private readonly Func<PanelSnapshot?> read;
    public override bool Live => true;

    public TuiWorkspacePanelPage(TuiHostContext context, Func<PanelSnapshot?> read, Func<Task> invoke) : base(context)
    {
        this.read = read;
        actions = TuiWidgets.Button("Действия", () => Context.Perform(invoke));
        Add(actions, text);
    }

    public override Task RefreshAsync()
    {
        if (Detached) return Task.CompletedTask;
        var panel = read();
        actions.Visible = Context.MayUse("control") && panel?.Content?.Actions?.Count > 0;
        text.Y = actions.Visible ? 2 : 0;
        var value = panel is null ? "Представление модуля недоступно." : string.Join('\n', TerminalPanelRenderer.Render(panel, Viewport.Width));
        if (text.Text != value)
        {
            var viewport = text.Viewport;
            text.Text = value;
            text.Viewport = viewport;
        }
        return Task.CompletedTask;
    }
}
