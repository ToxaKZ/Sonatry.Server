using System.Globalization;
using Sonatry.Application;
using Xunit;

namespace Sonatry.Tests;

public sealed class SubtitleExportTests
{
    [Theory]
    [InlineData("srt", "1\n", ',')]
    [InlineData("vtt", "WEBVTT\n\n", '.')]
    public void ExportsCurrentFinalRevisionsInStartOrderWithSourceTiming(string format, string prefix, char separator)
    {
        var first = Segment(Guid.NewGuid(), TimeSpan.FromTicks(16_000), TimeSpan.FromTicks(19_000), "Old");
        var second = Segment(first.SessionId, TimeSpan.FromHours(25), TimeSpan.FromHours(25).Add(TimeSpan.FromSeconds(2)), "Later");
        var document = Document(first.SessionId, [
            second,
            first,
            first with { Revision = 2, Text = "First" },
            first with { SegmentId = Guid.NewGuid(), IsFinal = false, Text = "Interim" },
            first with { SegmentId = Guid.NewGuid(), End = first.Start, Text = "Invalid" },
            first with { SegmentId = Guid.NewGuid(), Text = " \r\n " },
            first with { SegmentId = Guid.NewGuid(), SessionId = Guid.NewGuid(), Text = "Wrong session" }
        ]);

        var expected = prefix + $"00:00:00{separator}001 --> 00:00:00{separator}002\nFirst\n\n" +
            (format == "srt" ? "2\n" : "") + $"25:00:00{separator}000 --> 25:00:02{separator}000\nLater\n\n";
        Assert.Equal(expected, TranscriptExport.Text(document, format));
    }

    [Fact]
    public void WrapsLongWordsWithoutSplittingGraphemesAndEscapesWebVttCueText()
    {
        var word = string.Concat(Enumerable.Repeat("ё\u0301", 63));
        var segment = Segment(Guid.NewGuid(), TimeSpan.Zero, TimeSpan.FromSeconds(3), word + "\n\n <x> & -->");
        var document = Document(segment.SessionId, [segment]);
        var lines = SubtitleExport.WebVtt(document).Split('\n');
        Assert.Equal(42, new StringInfo(lines[3]).LengthInTextElements);
        Assert.Equal(string.Concat(Enumerable.Repeat("ё\u0301", 42)), lines[3]);
        Assert.EndsWith(" &lt;x&gt; &amp; --&gt;", lines[4]);
        Assert.Equal("", lines[5]);
    }

    private static TranscriptSegment Segment(Guid sessionId, TimeSpan start, TimeSpan end, string text)
        => new(Guid.NewGuid(), sessionId, "system", start, end, text, "ru");

    private static TranscriptDocument Document(Guid id, IReadOnlyList<TranscriptSegment> segments)
    {
        var session = new SessionSnapshot(id, "Subtitles", SessionState.Completed, new(), [], DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch, 0, segments.Count, null);
        return new(1, session, segments);
    }
}
