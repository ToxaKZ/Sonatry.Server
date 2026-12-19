using Sonatry.Tui;
using Terminal.Gui.Views;

namespace Sonatry.Tests;

internal sealed class ExternalTuiTestForm : TuiPage
{
    public TextField Draft { get; } = new();
    public int Loads { get; private set; }

    public ExternalTuiTestForm(TuiHostContext context) : base(context) => Add(Draft);
    public override Task RefreshAsync()
    {
        Loads++;
        Draft.Text = "Loaded note";
        return Task.CompletedTask;
    }
}
