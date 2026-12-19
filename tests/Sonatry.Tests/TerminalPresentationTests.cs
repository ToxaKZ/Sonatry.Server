using System.Text.Json;
using Sonatry.Presentation;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalPresentationTests
{
    [Fact]
    public void PluginPanelRendersSharedDataAndRemovesTerminalControlSequences()
    {
        var panel = new PanelSnapshot(new("test", "External \u001b[2J\u202e title"),
            new([
                new("table", "Speakers", Columns: ["Name", "Status"], Rows: [["Alice", "review"]]),
                new("line", "Level", Series: [new("rms", [new(0, -70), new(1, -10)])], Minimum: -80, Maximum: 0),
                new("histogram", "Samples", Series: [new("bins", [new(0, 1), new(1, 5)])])
            ], [new("rename", "Rename", RequiresConfirmation: true)]));

        var rendered = TerminalPanelRenderer.Render(panel, 40);
        Assert.Contains(rendered, line => line.Contains("Alice", StringComparison.Ordinal));
        Assert.Contains(rendered, line => line.Contains("Rename", StringComparison.Ordinal));
        Assert.Contains(rendered, line => line.Contains('█'));
        Assert.All(rendered, line =>
        {
            Assert.True(line.Length <= 40);
            Assert.DoesNotContain('\u001b', line);
            Assert.DoesNotContain('\u202e', line);
        });
    }

    [Fact]
    public void MeetingSummaryRetainsEvidenceStalenessAndUserEdits()
    {
        var segmentId = Guid.NewGuid();
        var content = new MeetingAnalysisContent("Summary", [new("Decision", [new(segmentId, 2)])], [], [], "User draft",
            [new("Goal", "addressed", [new(segmentId, 2)], UserEdited: true)], [], FollowUpUserEdited: true);
        var artifact = new DerivedArtifact(Guid.NewGuid(), Guid.NewGuid(), "scope", "meeting-analysis", 1, "hash", [],
            new("test", "model", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(content));

        var lines = MeetingAnalysisPresenter.Lines(new(artifact, IsStale: true));
        Assert.Contains(lines, line => line.Contains("устарел", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(segmentId.ToString()[..8] + " r2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Goal: addressed (исправлено пользователем)", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Follow-up черновик (исправлено пользователем)", StringComparison.Ordinal));
        Assert.Contains("User draft", lines);
    }
}
