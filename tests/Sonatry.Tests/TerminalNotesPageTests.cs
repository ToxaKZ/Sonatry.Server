using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalNotesPageTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DelayedNotesDoNotPaintAfterTheSessionOrSelectedReplicaChanges(bool changeSession)
    {
        var backend = new TerminalExtensionBackend("read,control");
        var registry = new TuiPluginRegistry();
        registry.Register(new TextTuiTestModule());
        using var shell = new TuiShell(new(backend, registry, backend.Capabilities));
        shell.Refresh(quiet: true);
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var page = new TuiNotesTextPage(shell.Context, () => result.Task);
        var pending = page.RefreshAsync();

        if (changeSession) shell.Context.SelectSession(backend.OtherSession.Id);
        else shell.Context.SelectSegment(backend.Segment.SegmentId);
        result.SetResult("Late text for the previous selection");
        await pending;

        Assert.Empty(Assert.Single(page.SubViews.OfType<TuiTextView>()).Text);
    }
}
