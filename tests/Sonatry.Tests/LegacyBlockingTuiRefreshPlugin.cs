using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class LegacyBlockingTuiRefreshPlugin : ITuiPlugin
{
    private int calls;
    public string Id => "legacy-blocking-refresh";
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Calls => Volatile.Read(ref calls);

    public async Task RefreshAsync(TuiHostContext context)
    {
        if (Interlocked.Increment(ref calls) != 1) return;
        Started.SetResult();
        await Release.Task;
    }
}
