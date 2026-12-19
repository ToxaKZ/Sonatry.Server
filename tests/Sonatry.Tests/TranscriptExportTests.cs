using System.Text.Json;
using Sonatry.Application;
using Xunit;

namespace Sonatry.Tests;

public sealed class TranscriptExportTests
{
    [Fact]
    public async Task JsonExportHidesFilePathsAndDeviceIdsWithoutChangingTheSession()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "transcript.json");
        var session = new SessionSnapshot(Guid.NewGuid(), "Meeting", SessionState.Completed, new(),
            [new("file", "wav", "/private/source.wav"), new("mic", "microphone", "private-device-id")],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1, 0, null);
        var document = new TranscriptDocument(1, session, []);
        await TranscriptExport.WriteJsonAsync(document, path);
        var json = await File.ReadAllTextAsync(path);
        Assert.Equal(JsonSerializer.Serialize(document, TranscriptExport.JsonOptions), json);
        Assert.DoesNotContain("/private/source.wav", json);
        Assert.DoesNotContain("private-device-id", json);
        var exported = JsonSerializer.Deserialize<TranscriptDocument>(json, TranscriptExport.JsonOptions)!;
        Assert.Equal(["file", "mic"], exported.Session.Tracks.Select(track => track.Id));
        Assert.All(exported.Session.Tracks, track => Assert.Equal("managed-audio", track.Location));
        Assert.Equal("/private/source.wav", session.Tracks[0].Location);
        Assert.Equal("private-device-id", session.Tracks[1].Location);
        if (!OperatingSystem.IsWindows())
        {
            var markdown = Path.Combine(directory.Path, "transcript.md");
            await TranscriptExport.WriteTextAsync(document, "md", markdown);
            Assert.Equal(TranscriptExport.Markdown(document), await File.ReadAllTextAsync(markdown));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(markdown));
        }
    }
}
