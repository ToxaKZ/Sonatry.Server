using Sonatry.Configuration;

namespace Sonatry.Tui;

public interface ITuiPlugin : IPlugin
{
    string Id { get; }
    PluginDefinition IPlugin.Definition => new(Id, "tui-extension", Title, []) { Roles = ["tui"] };
    string Title => Id;
    bool CanDisable => true;
    bool IsAvailable(TuiHostContext context) => true;
    IReadOnlyList<TuiTabContribution> Tabs => [];
    IReadOnlyList<TuiAnnotationContribution> Annotations => [];
    IReadOnlyList<TuiInspectorContribution> InspectorSections => [];
    IReadOnlyList<TuiStatusContribution> Statuses => [];
    IReadOnlyList<TuiNavigationContribution> Navigation => [];
    IReadOnlyList<TuiPanelContribution> Panels => [];
    IReadOnlyList<TuiActionContribution> Actions => [];
    Task RefreshAsync(TuiHostContext context) => Task.CompletedTask;
    Task RefreshAsync(TuiHostContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return RefreshAsync(context);
    }
}
