namespace Sonatry.Tests;

public sealed class BackpressureControl
{
    public int FramesProduced;
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
