using Terminal.Gui.ViewBase;

namespace Sonatry.Tui;

public sealed record TuiPanelContribution(string Id, string Region, Func<TuiHostContext, View> Create, string? Screen = null, int Order = 0);
