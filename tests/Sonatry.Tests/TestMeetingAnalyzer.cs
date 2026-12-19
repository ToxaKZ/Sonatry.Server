namespace Sonatry.Tests;

internal sealed class TestMeetingAnalyzer(TranscriptSegment segment) : IMeetingAnalyzer
{
    public string Id => "test-analysis";
    public TextProviderDescriptor Provider => new("test", "deterministic", true);
    public string Text { get; set; } = "Write documentation";
    public IReadOnlyList<ProposedTask>? Tasks { get; set; }
    public Task<MeetingAnalysisContent> AnalyzeAsync(MeetingAnalysisInput input, CancellationToken token)
        => Task.FromResult(new MeetingAnalysisContent("Summary", [], Tasks ?? [new(Text, [new(segment.SegmentId, segment.Revision)], "Alice", "Friday")], [],
            "Generated draft", [new("Documentation", "addressed", [new(segment.SegmentId, segment.Revision)])], []));
}
