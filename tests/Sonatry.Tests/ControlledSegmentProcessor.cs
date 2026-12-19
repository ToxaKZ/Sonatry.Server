namespace Sonatry.Tests;

internal sealed class ControlledSegmentProcessor(string id) : ISegmentPostprocessor
{
    public string Id => id;
    public string ConfigurationFingerprint => "lifecycle-test";
    public TextProviderDescriptor Provider => new("test", "controlled", true);
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<SegmentProcessingResult> ProcessAsync(SegmentProcessingInput input, CancellationToken token)
    {
        Started.TrySetResult();
        try { await Continue.Task.WaitAsync(token); }
        catch (OperationCanceledException) { Canceled.TrySetResult(); throw; }
        return new("Derived", "en", "test", new(input.Segment.SegmentId, input.Segment.Revision), []);
    }
}
