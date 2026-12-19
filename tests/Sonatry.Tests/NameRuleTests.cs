using Sonatry.Text.Rules;
using Xunit;

namespace Sonatry.Tests;

public sealed class NameRuleTests
{
    [Fact]
    public void NamesCooldownRevisionsAndSessionIsolation()
    {
        var rule = new NameMentionRule(new(["Антон", "Anton"], TimeSpan.FromSeconds(10)));
        var segment = new TranscriptSegment(Guid.NewGuid(), Guid.NewGuid(), "system", TimeSpan.Zero,
            TimeSpan.FromSeconds(2), "Антон, можешь проверить решение?", "ru");
        var notice = Assert.Single(rule.Evaluate(segment));
        Assert.Equal(segment.SegmentId, notice.SegmentId); Assert.Contains("решение", notice.Context);
        Assert.Empty(rule.Evaluate(segment with { Revision = 2 }));
        Assert.Empty(rule.Evaluate(segment with { SegmentId = Guid.NewGuid(), Start = TimeSpan.FromSeconds(5) }));
        Assert.Single(rule.Evaluate(segment with { SegmentId = Guid.NewGuid(), Start = TimeSpan.FromSeconds(11), End = TimeSpan.FromSeconds(13) }));
        Assert.Single(rule.Evaluate(segment with { SessionId = Guid.NewGuid() }));
        Assert.Empty(rule.Evaluate(segment with { SegmentId = Guid.NewGuid(), Text = "Антонов ответит позже." }));
        Assert.Empty(rule.Evaluate(segment with { SegmentId = Guid.NewGuid(), IsFinal = false }));
    }
}
