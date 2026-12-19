using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class ExternalTuiTestModule(IReadOnlyList<string>? requiredPermissions = null) : ITuiPlugin
{
    public const string Scope = "tui-extension-tests";
    public const string TabId = "test.external.tab";
    public const string CommandId = "test.external.command";
    public const string InspectorId = "test.external.inspector";
    public string Id => "test.external";
    public ExternalTuiTestPage? TabPage { get; private set; }
    public ExternalTuiTestPage? InspectorPage { get; private set; }
    public int Executions { get; private set; }
    public Guid? ExecutedSessionId { get; private set; }
    public Guid? ExecutedSegmentId { get; private set; }

    public bool IsAvailable(TuiHostContext context) => context.Capabilities?.ScopeId == Scope;
    public IReadOnlyList<TuiTabContribution> Tabs =>
    [
        new(TabId, "External test", context => TabPage = new(context), context => context.Session is not null, Order: 100)
    ];
    public IReadOnlyList<TuiActionContribution> Actions =>
    [
        new(CommandId, "Test command", context =>
        {
            Executions++;
            ExecutedSessionId = context.SessionId;
            ExecutedSegmentId = context.SelectedSegment?.SegmentId;
            return Task.CompletedTask;
        }, CanExecute: context => context.SelectedSegment is not null, RequiredPermissions: requiredPermissions ?? ["control"])
    ];
    public IReadOnlyList<TuiAnnotationContribution> Annotations =>
    [
        new("test.external.annotation", (_, _) => "External test annotation", context => context.SelectedSegment is not null)
    ];
    public IReadOnlyList<TuiInspectorContribution> InspectorSections =>
    [
        new(InspectorId, "External test inspector", context => InspectorPage = new(context), context => context.SelectedSegment is not null)
    ];
    public IReadOnlyList<TuiStatusContribution> Statuses =>
    [
        new("test.external.status", _ => "External test status", context => context.Session is not null)
    ];
}
