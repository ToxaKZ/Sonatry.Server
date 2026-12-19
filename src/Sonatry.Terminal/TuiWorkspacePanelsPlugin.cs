using Sonatry.Presentation;

namespace Sonatry.Tui;

public sealed class TuiWorkspacePanelsPlugin : ITuiPlugin
{
    private Guid? sessionId;
    private IReadOnlyList<PanelSnapshot> panels = [];
    private IReadOnlyDictionary<SourceReference, string> annotations = new Dictionary<SourceReference, string>();
    public string Id => "workspace-panels";
    public string Title => "Представления подключённых модулей";

    public IReadOnlyList<TuiTabContribution> Tabs => panels.Where(panel => panel.Definition.Region == "tab")
        .Select(panel => new TuiTabContribution(TabId(panel.Definition.Id), panel.Definition.Title,
            context => Page(context, panel.Definition.Id), Available, panel.Definition.Order)).ToArray();

    public IReadOnlyList<TuiInspectorContribution> InspectorSections => panels.Where(panel => panel.Definition.Region == "inspector")
        .Select(panel => new TuiInspectorContribution("shared-inspector." + panel.Definition.Id, panel.Definition.Title,
            context => Page(context, panel.Definition.Id), Available, panel.Definition.Order, Height: 8)).ToArray();

    public IReadOnlyList<TuiAnnotationContribution> Annotations => [new("shared-annotations", (context, segment) =>
        Available(context) ? annotations.GetValueOrDefault(new(segment.SegmentId, segment.Revision)) : null)];

    public IReadOnlyList<TuiActionContribution> Actions => panels.Where(panel => panel.Definition.Region == "tab" &&
            !string.IsNullOrWhiteSpace(panel.Definition.CommandTitle))
        .Select(panel => new TuiActionContribution("shared-open." + panel.Definition.Id, panel.Definition.CommandTitle!, context =>
        {
            context.SelectTab(TabId(panel.Definition.Id));
            return Task.CompletedTask;
        }, CanExecute: Available, RequiredPermissions: ["read"]))
        .Concat(panels.SelectMany(panel => (panel.Content?.Actions ?? []).Where(action => action.ShowInCommands).Select(action =>
            new TuiActionContribution("shared-action." + panel.Definition.Id + "." + action.Id, action.Label,
                context => InvokeAsync(context, panel.Definition.Id, action), CanExecute: Available, RequiredPermissions: ["control"]))))
        .ToArray();

    public Task RefreshAsync(TuiHostContext context) => RefreshAsync(context, CancellationToken.None);

    public async Task RefreshAsync(TuiHostContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var request = ContextFor(context);
        if (sessionId != request.SessionId) Clear(request.SessionId);
        if (request.SessionId is null) { Clear(null); return; }
        var current = await context.Backend.PanelsAsync(request, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (context.SessionId != request.SessionId || Selected(context) != request.SelectedSource) return;
        panels = current;
        annotations = current.Where(panel => panel.Definition.Region == "annotation")
            .SelectMany(panel => panel.Content?.Annotations ?? []).GroupBy(annotation => annotation.Source)
            .ToDictionary(group => group.Key, group => string.Join('\n', group.Select(annotation => annotation.Text)));
    }

    private bool Available(TuiHostContext context) => context.SessionId.HasValue && context.SessionId == sessionId;
    private PanelSnapshot? Find(string id) => panels.FirstOrDefault(panel => panel.Definition.Id == id);
    private TuiPage Page(TuiHostContext context, string id)
        => new TuiWorkspacePanelPage(context, () => Available(context) ? Find(id) : null, () => ChooseActionAsync(context, id));

    private async Task ChooseActionAsync(TuiHostContext context, string id)
    {
        var actions = Find(id)?.Content?.Actions ?? [];
        if (!context.MayUse("control") || actions.Count == 0) return;
        var choice = TuiForms.ChooseIndex(context.App, "Действия модуля", actions.Select(action => action.Label).ToArray());
        if (choice.HasValue) await InvokeAsync(context, id, actions[choice.Value]);
    }

    private async Task InvokeAsync(TuiHostContext context, string id, PanelAction action)
    {
        if (!Available(context) || Find(id) is null) return;
        var request = ContextFor(context);
        var fields = (action.Inputs ?? []).Select(field => new TuiField(field.Id, field.Label, field.Default)).ToArray();
        var input = fields.Length == 0 ? new Dictionary<string, string>() : TuiForms.Edit(context.App, action.Label, fields, "Выполнить");
        if (input is null || action.RequiresConfirmation && !TuiForms.Confirm(context.App, action.Label, "Выполнить «" + action.Label + "»?")) return;
        await context.Backend.InvokePanelAsync(id, request, action, input);
        context.Refresh(quiet: true);
    }

    private void Clear(Guid? id)
    {
        sessionId = id; panels = [];
        annotations = new Dictionary<SourceReference, string>();
    }

    private static SourceReference? Selected(TuiHostContext context)
        => context.SelectedSegment is { } segment ? new(segment.SegmentId, segment.Revision) : null;
    private static string TabId(string id) => "shared-tab." + id;
    private static PanelContext ContextFor(TuiHostContext context) => new("session", context.SessionId, Session: context.Session)
    {
        Sources = context.Segments.Select(segment => new SourceReference(segment.SegmentId, segment.Revision)).ToArray(),
        SelectedSource = Selected(context)
    };
}
