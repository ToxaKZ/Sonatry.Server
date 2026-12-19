using Sonatry.Presentation;


namespace Sonatry.Tests;

internal sealed class ExternalTestPanel : IPanelProvider
{
    public PanelDefinition Definition => new("external-panel", "External");
    public ValueTask<PanelContent> ReadAsync(PanelContext context, CancellationToken token)
        => ValueTask.FromResult(new PanelContent([new("text", "External plugin content")], [new("test", "Test", RequiresConfirmation: true)]));
    public Task InvokeAsync(PanelContext context, string actionId, IReadOnlyDictionary<string, string> input, CancellationToken token) => Task.CompletedTask;
}
