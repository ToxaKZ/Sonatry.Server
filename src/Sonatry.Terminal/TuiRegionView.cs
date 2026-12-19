using Terminal.Gui.ViewBase;

namespace Sonatry.Tui;

public sealed class TuiRegionView : View
{
    public TuiRegionView(TuiHostContext context, string region, string? screen = null)
    {
        CanFocus = true; Width = Dim.Fill(); Height = Dim.Fill();
        View? previous = null;
        foreach (var contribution in context.Registry.InRegion(context, region, screen))
        {
            var view = contribution.Create(context);
            view.X = 0; view.Y = previous is null ? 0 : Pos.Bottom(previous); view.Width = Dim.Fill();
            Add(view); previous = view;
        }
    }
}
