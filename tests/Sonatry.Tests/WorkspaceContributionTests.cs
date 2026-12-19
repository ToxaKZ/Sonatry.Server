using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sonatry.Presentation;
using Sonatry.Tui;
using Sonatry.Web.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class WorkspaceContributionTests
{
    [Fact]
    public async Task SharedProviderAddsNativeTabCommandInspectorAndVersionedAnnotations()
    {
        var enabled = true;
        var backend = new TerminalExtensionBackend("read");
        backend.PanelReader = context => enabled ? Panels(context.Sources) : [];
        var registry = new TuiPluginRegistry();
        registry.Register(new TextTuiTestModule());
        registry.Register(new TuiWorkspacePanelsPlugin());
        var context = new TuiHostContext(backend, registry, backend.Capabilities);
        using var shell = new TuiShell(context);
        shell.SelectSession(backend.Session.Id);
        shell.SelectSegment(backend.Segment.SegmentId);

        Assert.Contains(registry.Tabs(context), tab => tab.Title == "External statistics");
        Assert.Single(registry.Inspector(context));
        Assert.Equal("Words: 3", Assert.Single(registry.Annotate(context, backend.Segment)));
        Assert.Empty(registry.Annotate(context, backend.Segment with { Revision = 2 }));
        var command = Assert.Single(registry.Commands(context));
        Assert.Equal("Show external statistics", command.Title);
        await command.Execute(context);
        Assert.Equal("shared-tab.external-stats", context.ActiveTabId);

        enabled = false;
        context.Refresh();
        Assert.Equal("text", context.ActiveTabId);
        Assert.DoesNotContain(registry.Tabs(context), tab => tab.Id.StartsWith("shared-tab.", StringComparison.Ordinal));
        Assert.Empty(registry.Commands(context));
        Assert.Empty(registry.Inspector(context));
        Assert.Empty(registry.Annotate(context, backend.Segment));
        Assert.Equal(backend.Segment.SegmentId, context.SelectedSegment?.SegmentId);
    }

    [Fact]
    public async Task WebUsesTheSameProviderTabAndNavigationCommand()
    {
        var panels = Panels([]);
        var tabs = await RenderAsync(panels, commands: false);
        var commands = await RenderAsync(panels, commands: true);
        Assert.Contains("External statistics", tabs);
        Assert.Contains("Show external statistics", commands);
        Assert.DoesNotContain("Show external statistics", tabs);
        Assert.Empty(await RenderAsync([], commands: false));
        Assert.Empty(await RenderAsync([], commands: true));
    }

    private static IReadOnlyList<PanelSnapshot> Panels(IReadOnlyList<SourceReference> sources) =>
    [
        new(new("external-stats", "External statistics", Region: "tab") { CommandTitle = "Show external statistics" }, new([new("text", "Three words")])) ,
        new(new("external-inspector", "Selected statistics", Region: "inspector"), new([new("text", "Selected segment details")])) ,
        new(new("external-annotations", "Word labels", Region: "annotation"), new([])
        { Annotations = sources.Select(source => new SegmentAnnotation(source, "Words: 3")).ToArray() })
    ];

    private static async Task<string> RenderAsync(IReadOnlyList<PanelSnapshot> panels, bool commands)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<WebWorkspaceModules>(ParameterView.FromDictionary(new Dictionary<string, object?>
            { [nameof(WebWorkspaceModules.Panels)] = panels, [nameof(WebWorkspaceModules.CommandsOnly)] = commands }));
            return WebUtility.HtmlDecode(component.ToHtmlString()).Trim();
        });
    }
}
