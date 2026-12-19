using System.Text.Json;
using Sonatry.Text.Llm;
using Xunit;

namespace Sonatry.Tests;

public sealed class SegmentResultsPanelTests
{
    [Fact]
    public async Task PanelFiltersItsConfiguredScopeBeforeLimitingRecentResults()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        var source = document.Segments[0];
        fixture.Workspace.Use(runtime =>
        {
            for (var index = 0; index < 8; index++)
                foreach (var scope in new[] { "selected", "other" })
                {
                    var content = new SegmentProcessingResult(scope, "ru", "translation", new(source.SegmentId, source.Revision), []);
                    runtime.Artifacts.SaveArtifact(new(Guid.NewGuid(), document.Session.Id, scope, "translation", 1, "synthetic", [],
                        new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(content)));
                }
            return true;
        });
        var panel = new SegmentResultsPanel("translation", () => fixture.Workspace.Use(runtime => runtime.Artifacts), "selected");
        var result = await panel.ReadAsync(new("session", document.Session.Id), default);
        var table = Assert.Single(result.Blocks, block => block.Kind == "table");
        Assert.Equal(5, table.Rows!.Count);
        Assert.All(table.Rows, row => Assert.Equal("selected", row[2]));
    }
}
