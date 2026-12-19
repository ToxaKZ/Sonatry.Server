namespace Sonatry.Tests;

internal sealed class TestPostprocessor(PostControl control, bool failure = false) : ISegmentPostprocessor
{
    public string Id => failure ? "failure" : "slow";
    public string ConfigurationFingerprint => "test";
    public TextProviderDescriptor Provider => new("fast-test", "deterministic", true);
    public async Task<SegmentProcessingResult> ProcessAsync(SegmentProcessingInput input, CancellationToken token)
    {
        if (failure) throw new SonatryException("test_failure", "Independent processor failure");
        control.Started.TrySetResult(); await control.Continue.Task.WaitAsync(token);
        return new("Translated", "en", "test", new(input.Segment.SegmentId, input.Segment.Revision), []);
    }
}
