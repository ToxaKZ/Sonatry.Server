using Sonatry.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class ManagedImportsTests
{
    [Fact]
    public async Task ManagedRecordingsArePrivateAndDanglingLinksAreRejected()
    {
        if (OperatingSystem.IsWindows()) return;
        await using var fixture = new ManagedDownloadsFixture();
        var imports = new ManagedImports(fixture.Workspace.Options);
        using var wav = new TemporaryWav(samples: 32);
        await using var stream = File.OpenRead(wav.Path);
        var receipt = await imports.SaveAsync(stream, "test.wav", stream.Length, default);
        var path = imports.Resolve(receipt.Id);
        var directory = Path.GetDirectoryName(path)!;
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(directory));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));

        var id = Guid.NewGuid();
        File.CreateSymbolicLink(Path.Combine(directory, id.ToString("N") + ".wav"), Path.Combine(directory, "missing"));
        Assert.Equal("unsafe_import_path", Assert.Throws<ServerException>(() => imports.Resolve(id)).Code);
    }

    [Fact]
    public async Task StreamingImportsUseActualBytesAgainstTheRemainingQuota()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var imports = new ManagedImports(fixture.Workspace.Options);
        var directory = Path.Combine(fixture.DirectoryPath, "imports");
        var existing = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".wav");
        using (var sparse = File.Create(existing)) sparse.SetLength(1024L * 1024 * 1024 - 128);
        using var wav = new TemporaryWav(samples: 32);
        await using var stream = File.OpenRead(wav.Path);

        var receipt = await imports.SaveAsync(stream, "test.wav", null, default);
        Assert.Equal(stream.Length, new FileInfo(imports.Resolve(receipt.Id)).Length);
        stream.Position = 0;
        var error = await Assert.ThrowsAsync<ServerException>(() => imports.SaveAsync(stream, "test.wav", 1, default));
        Assert.Equal("import_quota", error.Code);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }
}
