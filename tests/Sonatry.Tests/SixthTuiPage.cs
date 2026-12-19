using Sonatry.Tui;
using Terminal.Gui.Views;

namespace Sonatry.Tests;

public sealed class SixthTuiPage : TuiPage
{
    public SixthTuiPage(TuiHostContext context) : base(context) => Add(new Label { Text = "Native DLL loaded on the client" });
    public override Task RefreshAsync() => Task.CompletedTask;
}
