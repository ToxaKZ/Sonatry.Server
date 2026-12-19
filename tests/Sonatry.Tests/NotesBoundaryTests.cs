using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class NotesBoundaryTests
{
    [Fact]
    public async Task GenericShellRunsExternalModuleWithoutNotesCapability()
    {
        ITuiBackend backend = new TerminalExtensionBackend("read,control,configure");
        var fixture = (TerminalExtensionBackend)backend;
        var registry = new TuiPluginRegistry();
        registry.Register(new TextTuiTestModule());
        var external = new ExternalTuiTestModule();
        registry.Register(external);
        var notes = new TuiAnalysisPlugin();
        registry.Register(notes);
        using var shell = new TuiShell(new(backend, registry, fixture.Capabilities));
        shell.Refresh(quiet: true);
        shell.Context.SelectSegment(fixture.Segment.SegmentId);
        shell.Context.SelectTab(ExternalTuiTestModule.TabId);

        Assert.Null(backend.GetCapability<INotesBackend>());
        Assert.DoesNotContain(notes, registry.EnabledPlugins(shell.Context));
        Assert.DoesNotContain(registry.Tabs(shell.Context), tab => tab.Id == "summary");
        var command = Assert.Single(registry.Commands(shell.Context));
        await command.Execute(shell.Context);
        Assert.Equal(1, external.Executions);
        Assert.Equal(ExternalTuiTestModule.TabId, shell.Context.ActiveTabId);
        Assert.Equal("feature_unavailable", Assert.Throws<SonatryException>(() => backend.RequireNotes()).Code);
    }
}
