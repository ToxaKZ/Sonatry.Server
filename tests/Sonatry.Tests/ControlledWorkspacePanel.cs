using Sonatry.Presentation;

namespace Sonatry.Tests;

internal sealed class ControlledWorkspacePanel(string id, Func<PanelContext, CancellationToken, Task<PanelContent>> read) : IPanelProvider
{
    public PanelDefinition Definition { get; } = new(id, "Controlled workspace panel");
    public ValueTask<PanelContent> ReadAsync(PanelContext context, CancellationToken token) => new(read(context, token));
}
