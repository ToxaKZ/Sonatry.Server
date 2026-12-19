namespace Sonatry.Tests;

internal sealed class HostDisposalProbe(bool wait = false) : IAsyncDisposable
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Disposals { get; private set; }

    public async ValueTask DisposeAsync()
    {
        Disposals++;
        Started.TrySetResult();
        if (wait) await Release.Task;
    }
}
