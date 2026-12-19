using Sonatry.Tui;
using Terminal.Gui.Views;

namespace Sonatry.Tests;

public sealed class SixthTuiPlugin : ITuiPlugin
{
    public string Id => "sixth-native";
    public string Title => "Native DLL";
    public IReadOnlyList<TuiTabContribution> Tabs => [new("sixth-native.tab", "Native DLL", context => new SixthTuiPage(context))];
    public IReadOnlyList<TuiPanelContribution> Panels => [new("sixth-native.panel", "inspector", _ => new Label { Text = "Native DLL panel" })];
}
