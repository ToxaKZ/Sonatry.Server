using Terminal.Gui.ViewBase;

namespace Sonatry.Tui;

public abstract class TuiPage : View
{
    protected TuiPage(TuiHostContext context) { Context = context; CanFocus = true; }
    protected TuiHostContext Context { get; }
    protected ITuiBackend Backend => Context.Backend;
    public bool Detached { get; private set; }
    public virtual bool Live => false;
    public abstract Task RefreshAsync();
    public void Detach() { Detached = true; Dispose(); }
}
