using Sonatry.Tui;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalExtensionTests
{
    [Fact]
    public async Task ExternalModuleAddsATabAndContextualCommandThroughPublicContracts()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        shell.Context.SelectSegment(fixture.Backend.Segment.SegmentId);
        shell.Context.SelectTab(ExternalTuiTestModule.TabId);

        Assert.Equal(ExternalTuiTestModule.TabId, shell.Context.ActiveTabId);
        Assert.NotNull(fixture.Module.TabPage?.SuperView);
        Assert.Equal(fixture.Backend.Session.Id, fixture.Module.TabPage!.RefreshedSessionId);
        var command = Assert.Single(shell.Context.Registry.Commands(shell.Context));
        await command.Execute(shell.Context);
        Assert.Equal(1, fixture.Module.Executions);
        Assert.Equal(fixture.Backend.Session.Id, fixture.Module.ExecutedSessionId);
        Assert.Equal(fixture.Backend.Segment.SegmentId, fixture.Module.ExecutedSegmentId);
    }

    [Fact]
    public void DisablingSelectedModuleRemovesAllItsContributionsAndReturnsToText()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var context = shell.Context;
        context.SelectSegment(fixture.Backend.Segment.SegmentId);
        context.SelectTab(ExternalTuiTestModule.TabId);
        Assert.Single(context.Registry.Annotate(context, fixture.Backend.Segment));
        Assert.Single(context.Registry.Inspector(context));
        Assert.Single(context.Registry.Status(context));
        var removedTab = fixture.Module.TabPage!;
        var removedInspector = fixture.Module.InspectorPage!;

        context.SetModuleEnabled(fixture.Module.Id, false);

        Assert.Equal("text", context.ActiveTabId);
        Assert.Equal("text", Assert.Single(context.Registry.Tabs(context)).Id);
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Annotate(context, fixture.Backend.Segment));
        Assert.Empty(context.Registry.Inspector(context));
        Assert.Empty(context.Registry.Status(context));
        Assert.True(removedTab.Detached);
        Assert.True(removedInspector.Detached);
        Assert.NotNull(fixture.Text.Page?.SuperView);
        Assert.False(fixture.Text.Page!.Detached);
        Assert.Equal(fixture.Backend.Segment.SegmentId, context.SelectedSegment?.SegmentId);
        context.SelectTab(ExternalTuiTestModule.TabId);
        Assert.Equal("text", context.ActiveTabId);
    }

    [Fact]
    public void RepeatedEnableRestoresOneCopyOfEachContribution()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var context = shell.Context;
        context.SelectSegment(fixture.Backend.Segment.SegmentId);
        for (var iteration = 0; iteration < 3; iteration++)
        {
            context.SetModuleEnabled(fixture.Module.Id, false);
            context.SetModuleEnabled(fixture.Module.Id, true);
            context.SetModuleEnabled(fixture.Module.Id, true);
            Assert.Single(context.Registry.Tabs(context), tab => tab.Id == ExternalTuiTestModule.TabId);
            Assert.Single(context.Registry.Commands(context));
            Assert.Single(context.Registry.Annotate(context, fixture.Backend.Segment));
            Assert.Single(context.Registry.Inspector(context));
            Assert.Single(context.Registry.Status(context));
            context.SelectTab(ExternalTuiTestModule.TabId);
            Assert.False(fixture.Module.TabPage!.Detached);
        }
    }

    [Fact]
    public void SegmentSelectionFiltersInspectorAnnotationsAndCommands()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var context = shell.Context;
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Inspector(context));
        Assert.Empty(context.Registry.Annotate(context, fixture.Backend.Segment));
        context.SelectSegment(fixture.Backend.Segment.SegmentId);
        Assert.Single(context.Registry.Commands(context));
        Assert.Single(context.Registry.Inspector(context));
        Assert.Single(context.Registry.Annotate(context, fixture.Backend.Segment));
        var inspector = fixture.Module.InspectorPage!;
        context.SelectSegment(null);
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Inspector(context));
        Assert.Empty(context.Registry.Annotate(context, fixture.Backend.Segment));
        Assert.True(inspector.Detached);
    }

    [Fact]
    public void QuietPollingPreservesUnsavedTextInANonLiveForm()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var form = new ExternalTuiTestForm(shell.Context);
        shell.Context.Show(form);
        shell.Context.Refresh(quiet: true);
        Assert.Equal(1, form.Loads);
        form.Draft.Text = "Unsaved user edit";

        for (var poll = 0; poll < 3; poll++) shell.Context.Refresh(quiet: true);

        Assert.Equal("Unsaved user edit", form.Draft.Text);
        Assert.Equal(1, form.Loads);
        Assert.False(form.Detached);
        Assert.NotNull(form.SuperView);
    }

    [Fact]
    public void SwitchingSessionsClearsOldSelectionAndRefreshesTheExternalPageContext()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var context = shell.Context;
        context.SelectSegment(fixture.Backend.Segment.SegmentId);
        context.SelectTab(ExternalTuiTestModule.TabId);
        var previousPage = fixture.Module.TabPage!;
        var sessions = Descendants(shell).OfType<ListView>().Single(view => view.Id == "sonatry.sessions");
        Assert.Equal(0, sessions.Value ?? -1);

        context.SelectSession(fixture.Backend.OtherSession.Id);

        Assert.Equal(fixture.Backend.OtherSession.Id, context.SessionId);
        Assert.Equal(3, sessions.Value ?? -1);
        Assert.Null(context.SelectedSegment);
        Assert.True(previousPage.Detached);
        Assert.Equal(ExternalTuiTestModule.TabId, context.ActiveTabId);
        Assert.Equal(fixture.Backend.OtherSegment.SegmentId, Assert.Single(context.Segments).SegmentId);
        Assert.NotSame(previousPage, fixture.Module.TabPage);
        Assert.Equal(fixture.Backend.OtherSession.Id, fixture.Module.TabPage!.RefreshedSessionId);
        Assert.Null(fixture.Module.TabPage.RefreshedSegmentId);
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Inspector(context));
        context.SelectSegment(fixture.Backend.OtherSegment.SegmentId);
        Assert.Equal(fixture.Backend.OtherSegment.SegmentId, context.SelectedSegment?.SegmentId);
        Assert.Single(context.Registry.Commands(context));
    }

    [Fact]
    public void SegmentNavigationCrossesTheBoundedTranscriptWindowWithoutLosingSelection()
    {
        var fixture = Create(segmentCount: 205);
        using var shell = fixture.Shell;
        var context = shell.Context;
        Assert.Equal(100, context.Segments.Count);
        context.NavigateTranscript(0);
        Assert.Equal(0, context.SegmentOffset);
        Assert.Equal(fixture.Backend.Segments[0].SegmentId, context.SelectedSegment?.SegmentId);
        context.SelectSegment(fixture.Backend.Segments[99].SegmentId);

        context.SelectRelativeSegment(1);
        Assert.Equal(fixture.Backend.Segments[100].SegmentId, context.SelectedSegment?.SegmentId);
        Assert.InRange(context.Segments.Count, 1, 100);
        context.SelectRelativeSegment(-1);
        Assert.Equal(fixture.Backend.Segments[99].SegmentId, context.SelectedSegment?.SegmentId);
        var offset = context.SegmentOffset;
        context.Refresh(quiet: true);
        Assert.False(context.FollowTail);
        Assert.Equal(offset, context.SegmentOffset);
        Assert.Equal(fixture.Backend.Segments[99].SegmentId, context.SelectedSegment?.SegmentId);
    }

    [Fact]
    public void ExplicitRefreshUpdatesEffectivePermissionHints()
    {
        var fixture = Create("read,control");
        using var shell = fixture.Shell;
        shell.Context.SelectSegment(fixture.Backend.Segment.SegmentId);
        Assert.Single(shell.Context.Registry.Commands(shell.Context));
        fixture.Backend.Capabilities = fixture.Backend.Capabilities with { Permissions = ["read"] };

        shell.Context.Refresh();

        Assert.False(shell.Context.MayUse("control"));
        Assert.Empty(shell.Context.Registry.Commands(shell.Context));
        Assert.Equal(new[] { "read" }, shell.Context.Capabilities!.Permissions);
    }

    [Fact]
    public void ApplyingSettingsDuringQuietPollStillReloadsProfiles()
    {
        var fixture = Create();
        using var shell = fixture.Shell;
        var context = shell.Context;
        var before = context.Capabilities!.ActiveProfile;
        var blocked = new TaskCompletionSource();
        fixture.Backend.SessionListGate = blocked.Task;
        context.Refresh(quiet: true);
        var profile = new SessionProfile("with-translation", Postprocessors: ["translator"]);
        fixture.Backend.Capabilities = fixture.Backend.Capabilities with
        {
            ActiveProfile = profile.Id,
            Profiles = new Dictionary<string, SessionProfile> { [profile.Id] = profile }
        };
        context.Refresh();
        Assert.Equal(before, context.Capabilities.ActiveProfile);

        blocked.SetResult();

        Assert.Equal(profile.Id, context.Capabilities.ActiveProfile);
        Assert.Equal("translator", Assert.Single(context.Capabilities.Profiles[profile.Id].Postprocessors!));
    }

    [Fact]
    public void SessionScopedContributionsStayHiddenWithoutASession()
    {
        var fixture = Create(includeSession: false);
        using var shell = fixture.Shell;
        var context = shell.Context;
        Assert.Null(context.Session);
        Assert.Equal("text", Assert.Single(context.Registry.Tabs(context)).Id);
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Inspector(context));
        Assert.Empty(context.Registry.Annotate(context, fixture.Backend.Segment));
        Assert.Empty(context.Registry.Status(context));
    }

    [Fact]
    public void UnavailableEnabledModuleContributesNothing()
    {
        var fixture = Create(scope: "another-scope");
        using var shell = fixture.Shell;
        var context = shell.Context;
        context.SelectSegment(fixture.Backend.Segment.SegmentId);
        Assert.True(context.Registry.IsEnabled(fixture.Module.Id));
        Assert.DoesNotContain(fixture.Module, context.Registry.EnabledPlugins(context));
        Assert.Equal("text", Assert.Single(context.Registry.Tabs(context)).Id);
        Assert.Empty(context.Registry.Commands(context));
        Assert.Empty(context.Registry.Inspector(context));
        Assert.Empty(context.Registry.Annotate(context, fixture.Backend.Segment));
        Assert.Empty(context.Registry.Status(context));
    }

    [Theory]
    [InlineData("read", false)]
    [InlineData("read,control", true)]
    [InlineData("read,configure", false)]
    [InlineData(null, true)]
    public void CommandsRespectEffectiveRightsAndLegacyUnknownRights(string? permissions, bool visible)
    {
        var fixture = Create(permissions);
        using var shell = fixture.Shell;
        shell.Context.SelectSegment(fixture.Backend.Segment.SegmentId);
        Assert.Equal(visible, shell.Context.Registry.Commands(shell.Context).Any());
        Assert.Single(shell.Context.Registry.Tabs(shell.Context), tab => tab.Id == ExternalTuiTestModule.TabId);
    }

    [Theory]
    [InlineData("read,control", false)]
    [InlineData("read,configure", false)]
    [InlineData("read,control,configure", true)]
    public void EveryDeclaredCommandPermissionIsRequired(string permissions, bool visible)
    {
        var fixture = Create(permissions, commandPermissions: ["control", "configure"]);
        using var shell = fixture.Shell;
        shell.Context.SelectSegment(fixture.Backend.Segment.SegmentId);
        Assert.Equal(visible, shell.Context.Registry.Commands(shell.Context).Any());
    }

    private static (TuiShell Shell, TerminalExtensionBackend Backend, ExternalTuiTestModule Module, TextTuiTestModule Text) Create(
        string? permissions = "read,control,configure", string scope = ExternalTuiTestModule.Scope, bool includeSession = true,
        IReadOnlyList<string>? commandPermissions = null, int segmentCount = 1)
    {
        var backend = new TerminalExtensionBackend(permissions, scope, includeSession, segmentCount);
        var registry = new TuiPluginRegistry();
        var text = new TextTuiTestModule();
        var module = new ExternalTuiTestModule(commandPermissions);
        registry.Register(text);
        registry.Register(module);
        var shell = new TuiShell(new(backend, registry, backend.Capabilities));
        shell.Refresh(quiet: true);
        return (shell, backend, module, text);
    }

    private static IEnumerable<View> Descendants(View parent)
    {
        foreach (var child in parent.SubViews)
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
