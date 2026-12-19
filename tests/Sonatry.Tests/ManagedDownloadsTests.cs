using System.Text;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Application;
using Sonatry.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class ManagedDownloadsTests
{
    [Theory]
    [InlineData("json", "application/json")]
    [InlineData("markdown", "text/markdown")]
    [InlineData("srt", "application/x-subrip")]
    [InlineData("vtt", "text/vtt")]
    public async Task SharedExportProducesExactBytesAndSanitizesSourceLocations(string format, string contentType)
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        var result = await fixture.Catalog.InvokeAsync(fixture.Reader, "archive.export",
            new(JsonSerializer.SerializeToElement(new { sessionId = document.Session.Id, format })));
        var receipt = result.Deserialize<DownloadReceipt>(ApiJson.Options)!;
        var download = fixture.Downloads.Get(fixture.Reader, receipt.Id);
        var expected = document with { Session = fixture.Server.Session(fixture.Reader, document.Session.Id) };
        var text = format == "json" ? JsonSerializer.Serialize(expected, ApiJson.Options) : TranscriptExport.Text(expected, format);
        Assert.Equal(Encoding.UTF8.GetBytes(text), await File.ReadAllBytesAsync(download.Path));
        Assert.Equal(contentType, receipt.ContentType);
        Assert.Equal(new FileInfo(download.Path).Length, receipt.Length);
        Assert.Equal(receipt, download.Receipt);
        Assert.Contains("/transfers/v1/downloads/" + receipt.Id, receipt.Url);
        Assert.DoesNotContain(fixture.DirectoryPath, receipt.Url);
        Assert.DoesNotContain("private-source-location.wav", text);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(download.Path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.ChangeExtension(download.Path, ".json")));
        }
    }

    [Fact]
    public async Task DownloadsRequireReadPermissionAndUnknownIdsFailClosed()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        var receipt = await fixture.Downloads.SaveAsync(document.Session.Id, "report.txt", "text/plain", new MemoryStream("public"u8.ToArray()));
        var actor = new AccessIdentity("control-only", ["control"]);
        Assert.Equal("forbidden", Assert.Throws<ServerException>(() => fixture.Downloads.Get(actor, receipt.Id)).Code);
        Assert.Equal("forbidden", (await Assert.ThrowsAsync<ServerException>(() => fixture.Downloads.RegisterAudioAsync(actor, document.Session.Id, "file"))).Code);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Downloads.Get(fixture.Reader, Guid.NewGuid())).Code);
    }

    [Fact]
    public async Task RetainedAudioUsesExistingFileAndPreservesBytes()
    {
        await using var fixture = new ManagedDownloadsFixture();
        using var wav = new TemporaryWav(samples: 97);
        var document = fixture.SeedMeeting();
        fixture.Archive.RetainAudio(document.Session.Id, "file", wav.Path);
        var retained = Assert.Single(fixture.Archive.GetAudio(document.Session.Id));
        var receipt = await fixture.Downloads.RegisterAudioAsync(fixture.Reader, document.Session.Id, "file");
        var download = fixture.Downloads.Get(fixture.Reader, receipt.Id);
        Assert.Equal(retained.Path, download.Path);
        Assert.Equal(await File.ReadAllBytesAsync(wav.Path), await File.ReadAllBytesAsync(download.Path));
        Assert.Equal("audio/wav", receipt.ContentType);
        Assert.Empty(Directory.GetFiles(fixture.DownloadsPath, "*.bin"));
        Assert.Single(Directory.GetFiles(fixture.DownloadsPath, "*.json"));
    }

    [Fact]
    public async Task LargeRetainedAudioIsRegisteredAsMetadataWithoutCopyingItsContents()
    {
        await using var fixture = new ManagedDownloadsFixture();
        using var wav = new TemporaryWav(samples: 97);
        var document = fixture.SeedMeeting();
        fixture.Archive.RetainAudio(document.Session.Id, "file", wav.Path);
        var retained = Assert.Single(fixture.Archive.GetAudio(document.Session.Id));
        using (var sparse = File.OpenWrite(retained.Path)) sparse.SetLength(ManagedDownloads.MaximumBytes + 1);
        var receipt = await fixture.Downloads.RegisterAudioAsync(fixture.Reader, document.Session.Id, "file");
        Assert.Equal(ManagedDownloads.MaximumBytes + 1, receipt.Length);
        Assert.Equal(retained.Path, fixture.Downloads.Get(fixture.Reader, receipt.Id).Path);
        Assert.Empty(Directory.GetFiles(fixture.DownloadsPath, "*.bin"));
        Assert.True(new FileInfo(Assert.Single(Directory.GetFiles(fixture.DownloadsPath, "*.json"))).Length < 8192);
    }

    [Fact]
    public async Task MeetingDeletionRemovesOnlyItsDownloadsAndInvalidatesReceipts()
    {
        await using var fixture = new ManagedDownloadsFixture();
        using var wav = new TemporaryWav(samples: 97);
        var first = fixture.SeedMeeting();
        var second = fixture.SeedMeeting("Other public meeting");
        fixture.Archive.RetainAudio(first.Session.Id, "file", wav.Path);
        var audio = await fixture.Downloads.RegisterAudioAsync(fixture.Reader, first.Session.Id, "file");
        var exported = await fixture.Downloads.SaveAsync(first.Session.Id, "first.txt", "text/plain", new MemoryStream("first"u8.ToArray()));
        var other = await fixture.Downloads.SaveAsync(second.Session.Id, "second.txt", "text/plain", new MemoryStream("second"u8.ToArray()));
        var ownedPath = fixture.Downloads.Get(fixture.Reader, exported.Id).Path;
        await fixture.Server.DeleteMeeting(fixture.Owner, first.Session.Id, confirmed: true);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Downloads.Get(fixture.Reader, exported.Id)).Code);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Downloads.Get(fixture.Reader, audio.Id)).Code);
        Assert.False(File.Exists(ownedPath));
        Assert.Equal("second", await File.ReadAllTextAsync(fixture.Downloads.Get(fixture.Reader, other.Id).Path));
    }

    [Fact]
    public async Task CorruptUnrelatedMetadataDoesNotInterruptMeetingDeletion()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        var receipt = await fixture.Downloads.SaveAsync(document.Session.Id, "report.txt", "text/plain", new MemoryStream("public"u8.ToArray()));
        var path = fixture.Downloads.Get(fixture.Reader, receipt.Id).Path;
        var corruptId = Guid.NewGuid();
        await File.WriteAllTextAsync(Path.Combine(fixture.DownloadsPath, corruptId.ToString("N") + ".json"), "{\"id\":");
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Downloads.Get(fixture.Reader, corruptId)).Code);
        await fixture.Server.DeleteMeeting(fixture.Owner, document.Session.Id, confirmed: true);
        Assert.Empty(fixture.Archive.List());
        Assert.False(File.Exists(path));
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => fixture.Downloads.Get(fixture.Reader, receipt.Id)).Code);
    }

    [Fact]
    public async Task MetadataWithTheWrongIdCannotDeleteAnotherMeetingsExport()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var first = fixture.SeedMeeting();
        var second = fixture.SeedMeeting("Other meeting");
        var other = await fixture.Downloads.SaveAsync(second.Session.Id, "other.txt", "text/plain", new MemoryStream("other"u8.ToArray()));
        var misplaced = Path.Combine(fixture.DownloadsPath, Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(misplaced, JsonSerializer.Serialize(new { id = other.Id, sessionId = first.Session.Id }));

        await fixture.Server.DeleteMeeting(fixture.Owner, first.Session.Id, confirmed: true);

        Assert.Equal("other", await File.ReadAllTextAsync(fixture.Downloads.Get(fixture.Reader, other.Id).Path));
    }

    [Fact]
    public async Task SymbolicDownloadDirectoryAndDanglingMetadataAreRejected()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        var target = Path.Combine(fixture.DirectoryPath, "elsewhere");
        Directory.CreateDirectory(target);
        Directory.CreateSymbolicLink(fixture.DownloadsPath, target);
        try
        {
            Assert.Equal("unsafe_download_path", (await Assert.ThrowsAsync<ServerException>(() => fixture.Downloads.SaveAsync(document.Session.Id,
                "report.txt", "text/plain", new MemoryStream("public"u8.ToArray())))).Code);
            Assert.Empty(Directory.GetFiles(target));
        }
        finally { Directory.Delete(fixture.DownloadsPath); }
        Directory.CreateDirectory(fixture.DownloadsPath);
        var id = Guid.NewGuid();
        File.CreateSymbolicLink(Path.Combine(fixture.DownloadsPath, id.ToString("N") + ".json"), Path.Combine(target, "missing.json"));
        Assert.Equal("unsafe_download_path", Assert.Throws<ServerException>(() => fixture.Downloads.Get(fixture.Reader, id)).Code);
    }

    [Fact]
    public async Task MetadataQuotaRejectsExportsAndAudioWithoutLeavingFiles()
    {
        await using var fixture = new ManagedDownloadsFixture();
        using var wav = new TemporaryWav(samples: 97);
        var document = fixture.SeedMeeting();
        fixture.Archive.RetainAudio(document.Session.Id, "file", wav.Path);
        Directory.CreateDirectory(fixture.DownloadsPath);
        for (var index = 0; index < 1024; index++) File.WriteAllText(Path.Combine(fixture.DownloadsPath, index + ".json"), "{}");
        Assert.Equal("download_quota", (await Assert.ThrowsAsync<ServerException>(() => fixture.Downloads.SaveAsync(document.Session.Id,
            "report.txt", "text/plain", new MemoryStream("public"u8.ToArray())))).Code);
        Assert.Equal("download_quota", (await Assert.ThrowsAsync<ServerException>(() => fixture.Downloads.RegisterAudioAsync(fixture.Reader, document.Session.Id, "file"))).Code);
        Assert.Empty(Directory.GetFiles(fixture.DownloadsPath, "*.bin"));
        Assert.Equal(1024, Directory.GetFiles(fixture.DownloadsPath, "*.json").Length);
    }

    [Fact]
    public async Task RemainingByteQuotaIsCheckedBeforeWritingPastIt()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var document = fixture.SeedMeeting();
        Directory.CreateDirectory(fixture.DownloadsPath);
        var quotaFile = Path.Combine(fixture.DownloadsPath, "quota.bin");
        using (var sparse = File.Create(quotaFile)) sparse.SetLength(1024L * 1024 * 1024 - 1);
        Assert.Equal("download_too_large", (await Assert.ThrowsAsync<ServerException>(() => fixture.Downloads.SaveAsync(document.Session.Id,
            "report.txt", "text/plain", new MemoryStream("public"u8.ToArray())))).Code);
        Assert.Equal(quotaFile, Assert.Single(Directory.GetFiles(fixture.DownloadsPath, "*.bin")));
        Assert.Empty(Directory.GetFiles(fixture.DownloadsPath, "*.json"));
    }
}
