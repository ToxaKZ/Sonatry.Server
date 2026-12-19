using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed class TuiValidatedDialog(Func<string?> validate) : Dialog
{
    protected override bool OnAccepting(CommandEventArgs args)
    {
        View? source = null;
        args.Context?.Source?.TryGetTarget(out source);
        if (source is not Button || source == DefaultAcceptView)
        {
            var error = validate();
            if (error is not null)
            {
                MessageBox.ErrorQuery(App!, "Проверьте значение", TuiWidgets.Safe(error), "Закрыть");
                return true;
            }
        }
        return base.OnAccepting(args);
    }
}
