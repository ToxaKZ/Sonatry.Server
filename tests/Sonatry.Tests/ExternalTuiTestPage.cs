using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class ExternalTuiTestPage(TuiHostContext context) : TuiPage(context)
{
    public Guid? RefreshedSessionId { get; private set; }
    public Guid? RefreshedSegmentId { get; private set; }

    public override Task RefreshAsync()
    {
        RefreshedSessionId = Context.SessionId;
        RefreshedSegmentId = Context.SelectedSegment?.SegmentId;
        return Task.CompletedTask;
    }
}
