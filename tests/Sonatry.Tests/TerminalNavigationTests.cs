using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Tui;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalNavigationTests
{
    [Fact]
    public void InteractivePagesKeepKeyboardFocusReachableThroughTheirContainers()
    {
        using var client = new SonatryClient(new Uri("http://127.0.0.1:1"), "unused-test-token");
        var backend = new RemoteTuiBackend(client, new Uri("http://127.0.0.1:1"));
        var capabilities = new HostCapabilities(Guid.NewGuid(), "tests", [], new Dictionary<string, SessionProfile> { ["local"] = new() }, "local", false, 1024, []);
        var modules = new TuiPluginRegistry();
        modules.Register(new TuiNotesPlugin());
        using var shell = new TuiShell(new(backend, modules, capabilities));
        var context = new TuiHostContext(backend, modules, capabilities);
        using var meeting = new TuiTranscriptPage(context);
        using var capture = new TuiCapturePage(context);
        using var settings = new TuiSettingsPage(context);

        foreach (var page in new View[] { shell, meeting, capture, settings })
        {
            foreach (var control in Descendants(page).Where(view => view is Button or TextField or TuiTextView or CheckBox or ListView))
            {
                for (View? ancestor = control; ancestor is not null; ancestor = ancestor.SuperView)
                    Assert.True(ancestor.CanFocus, $"{control.GetType().Name} cannot receive keyboard focus through {ancestor.GetType().Name}.");
            }
        }
    }

    private static IEnumerable<View> Descendants(View view)
        => view.SubViews.SelectMany(child => new[] { child }.Concat(Descendants(child)));
}
