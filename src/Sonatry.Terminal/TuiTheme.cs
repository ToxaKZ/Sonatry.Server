using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Sonatry.Tui;

public static class TuiTheme
{
    public static Scheme Base { get; } = new()
    {
        Normal = new Attribute("#d9e4ec", "#0b1117"),
        Focus = new Attribute("#ffffff", "#16322f"),
        HotNormal = new Attribute("#65d8c8", "#0b1117"),
        HotFocus = new Attribute("#e9bf71", "#16322f"),
        Highlight = new Attribute("#ffffff", "#16322f"),
        Active = new Attribute("#ffffff", "#16322f"),
        HotActive = new Attribute("#e9bf71", "#16322f"),
        Editable = new Attribute("#d9e4ec", "#101820"),
        Disabled = new Attribute("#627682", "#0b1117"),
        ReadOnly = new Attribute("#d9e4ec", "#0b1117")
    };
    public static Scheme Accent { get; } = new(Base)
    {
        Normal = new Attribute("#65d8c8", "#0b1117"),
        Focus = new Attribute("#ffffff", "#16322f")
    };
    public static Scheme Muted { get; } = new(Base) { Normal = new Attribute("#8a9dab", "#0b1117") };
    public static Scheme Title { get; } = new(Base) { Normal = new Attribute("#d9e4ec", "#0b1117", TextStyle.Bold) };
    public static Scheme Pane { get; } = new(Base)
    {
        Normal = new Attribute("#d9e4ec", "#101820"),
        HotNormal = new Attribute("#65d8c8", "#101820"),
        ReadOnly = new Attribute("#d9e4ec", "#101820"),
        Disabled = new Attribute("#627682", "#101820")
    };
    public static Scheme PaneMuted { get; } = new(Pane) { Normal = new Attribute("#8a9dab", "#101820") };
    public static Scheme PaneTitle { get; } = new(Pane) { Normal = new Attribute("#d9e4ec", "#101820", TextStyle.Bold) };
    public static Scheme PaneAccent { get; } = new(Pane) { Normal = new Attribute("#65d8c8", "#101820", TextStyle.Bold) };
    public static Scheme Divider { get; } = new(Base) { Normal = new Attribute("#2b3b48", "#0b1117") };
    public static Scheme Mode { get; } = new(Base) { Normal = new Attribute("#0b1117", "#65d8c8", TextStyle.Bold) };
    public static Scheme Purple { get; } = new(Base)
    {
        Normal = new Attribute("#b394e2", "#0b1117"),
        Focus = new Attribute("#d6b5ff", "#16322f")
    };
    public static Scheme Primary { get; } = new(Base)
    {
        Normal = new Attribute("#65d8c8", "#16322f", TextStyle.Bold),
        Focus = new Attribute("#0b1117", "#65d8c8", TextStyle.Bold)
    };
    public static void Apply(View view, Scheme? scheme = null) => view.SetScheme(scheme ?? Base);
}
