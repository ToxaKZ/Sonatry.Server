using Sonatry.Audio.Segmentation;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Core;
using Sonatry.Storage.Sqlite;
using Xunit;

namespace Sonatry.Tests;

public sealed class ArchiveTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DuplicateDeliveryNewRevisionsSearchNotesAndRetentionSurviveRestart(int channels)
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav(channels: channels);
        var snapshot = Snapshot();
        var segment = Segment(snapshot.Id);
        string retained;
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            archive.SaveSession(snapshot);
            archive.SaveSegment(segment); archive.SaveSegment(segment);
            Assert.Single(archive.Get(snapshot.Id).Segments);
            archive.SaveSegment(segment with { Revision = 2, Text = "Обновлённое решение о запуске" });
            archive.SaveSegment(segment);
            Assert.Empty(archive.Search("старое"));
            var hit = Assert.Single(archive.Search("решение запуске"));
            Assert.Equal(segment.SegmentId, hit.SegmentId); Assert.Equal(TimeSpan.FromSeconds(2), hit.Start);
            Assert.Equal(2, Assert.Single(archive.Get(snapshot.Id).Segments).Revision);
            archive.SetNotes(snapshot.Id, "Согласовать дату");
            archive.RetainAudio(snapshot.Id, "file", wav.Path);
            archive.RetainAudio(snapshot.Id, "file", wav.Path);
            retained = Assert.Single(archive.GetAudio(snapshot.Id)).Path;
            Assert.Equal(File.ReadAllBytes(wav.Path), File.ReadAllBytes(retained));
        }
        using (var reopened = new SqliteMeetingArchive(directory.Database))
        {
            Assert.Equal(SessionState.Completed, reopened.Get(snapshot.Id).Session.State);
            Assert.Equal("Согласовать дату", reopened.GetNotes(snapshot.Id));
            Assert.Single(reopened.Search("решение"));
            reopened.Delete(snapshot.Id);
            Assert.Empty(reopened.List()); Assert.Empty(reopened.Search("решение"));
            Assert.False(File.Exists(retained));
            Assert.True(File.Exists(wav.Path));
            Assert.Throws<SonatryException>(() => reopened.Get(snapshot.Id));
        }
    }

    [Fact]
    public void RunningMeetingBecomesInterruptedWithPartialTextAfterRestart()
    {
        using var directory = new TemporaryDirectory();
        var snapshot = Snapshot() with { State = SessionState.Running, FinishedAt = null };
        using (var archive = new SqliteMeetingArchive(directory.Database))
        {
            archive.SaveSession(snapshot); archive.SaveSegment(Segment(snapshot.Id));
        }
        using var restarted = new SqliteMeetingArchive(directory.Database);
        var document = restarted.Get(snapshot.Id);
        Assert.Equal(SessionState.Interrupted, document.Session.State);
        Assert.Equal("host_interrupted", document.Session.Failure!.Code);
        Assert.Single(document.Segments);
    }

    [Fact]
    public void LegacyArchiveIsRejectedWithoutModification()
    {
        using var directory = new TemporaryDirectory();
        using (var connection = new SqliteConnection("Data Source=" + directory.Database))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE sessions(id TEXT PRIMARY KEY,snapshot TEXT); INSERT INTO sessions VALUES('legacy','preserved'); PRAGMA user_version=1;";
            command.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(directory.Database);
        Assert.Equal("incompatible_schema", Assert.Throws<SonatryException>(() => new SqliteMeetingArchive(directory.Database)).Code);
        Assert.Equal(before, File.ReadAllBytes(directory.Database));
    }

    [Fact]
    public void ArchiveRejectsConcurrentOwnersAndInvalidPagesQueries()
    {
        using var directory = new TemporaryDirectory();
        using var archive = new SqliteMeetingArchive(directory.Database);
        Assert.Equal("archive_in_use", Assert.Throws<SonatryException>(() => new SqliteMeetingArchive(directory.Database)).Code);
        Assert.Throws<SonatryException>(() => archive.List(-1));
        Assert.Throws<SonatryException>(() => archive.List(limit: 101));
        Assert.Throws<SonatryException>(() => archive.Search("\"*"));
        Assert.Empty(archive.Search("OR DROP TABLE sessions"));
    }

    private static SessionSnapshot Snapshot() => new(Guid.NewGuid(), "Встреча", SessionState.Completed,
        new(), [new("file", "wav", "source.wav")], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, 0, null);
    private static TranscriptSegment Segment(Guid session) => new(Guid.NewGuid(), session, "file",
        TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), "Старое решение", "ru");
}
