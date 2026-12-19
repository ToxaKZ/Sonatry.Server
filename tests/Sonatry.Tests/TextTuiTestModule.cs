using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class TextTuiTestModule : ITuiPlugin
{
    public string Id => "test.text";
    public bool CanDisable => false;
    public ExternalTuiTestPage? Page { get; private set; }
    public IReadOnlyList<TuiTabContribution> Tabs =>
    [
        new("text", "Text", context => Page = new(context), IsDefault: true)
    ];
}
