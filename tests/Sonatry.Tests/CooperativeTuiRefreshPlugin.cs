using System.Collections.Concurrent;
using Sonatry.Tui;

namespace Sonatry.Tests;

internal sealed class CooperativeTuiRefreshPlugin : ITuiPlugin
{
    private int active;
    public string Id => "cooperative-refresh";
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ConcurrentQueue<Guid?> Published { get; } = new();
    public int MaximumConcurrent { get; private set; }

    public async Task RefreshAsync(TuiHostContext context, CancellationToken token)
    {
        var id = context.SessionId;
        MaximumConcurrent = Math.Max(MaximumConcurrent, Interlocked.Increment(ref active));
        try
        {
            if (!Started.Task.IsCompleted)
            {
                Started.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            token.ThrowIfCancellationRequested();
            Published.Enqueue(id);
        }
        catch (OperationCanceledException) { Canceled.TrySetResult(); throw; }
        finally { Interlocked.Decrement(ref active); }
    }
}
