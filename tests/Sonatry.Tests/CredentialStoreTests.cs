using Sonatry.Configuration;
using Xunit;

namespace Sonatry.Tests;

public sealed class CredentialStoreTests
{
    [Fact]
    public void ReadsDoNotCreateStorageAndExplicitSetSupportsPrivateRotationAndRemoval()
    {
        using var temporary = new TemporaryDirectory();
        var configPath = Path.Combine(temporary.Path, "config.json");
        var directory = Path.Combine(temporary.Path, ".credentials");
        var service = CredentialService.ForConfiguration(configPath);

        Assert.Empty(service.ListNames());
        Assert.Null(service.Store.Get("openai"));
        Assert.False(Directory.Exists(directory));

        service.Set("openai", "fake-first-token");
        Assert.Equal(new[] { "openai" }, service.ListNames());
        Assert.Equal("fake-first-token", service.Store.Get("openai"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(directory));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(directory, "openai.secret")));
        }

        service.Set("openai", "fake-rotated-token");
        Assert.Equal("fake-rotated-token", service.Store.Get("openai"));
        Assert.Single(Directory.EnumerateFiles(directory));
        Assert.True(service.Remove("openai"));
        Assert.False(service.Remove("openai"));
        Assert.Null(service.Store.Get("openai"));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("/absolute")]
    [InlineData("nested/key")]
    [InlineData("..")]
    [InlineData("")]
    public void CredentialNamesCannotEscapeTheStore(string name)
    {
        using var temporary = new TemporaryDirectory();
        var store = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        Assert.Equal("invalid_credential_name", Assert.Throws<SonatryException>(() => store.Set(name, "fake-token")).Code);
        Assert.False(Directory.Exists(Path.Combine(temporary.Path, ".credentials")));
    }

    [Fact]
    public void InvalidSecretsDoNotOverwriteExistingCredential()
    {
        using var temporary = new TemporaryDirectory();
        var store = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        store.Set("openai", "fake-original");
        Assert.Throws<SonatryException>(() => store.Set("openai", "fake\nheader"));
        Assert.Throws<SonatryException>(() => store.Set("openai", ""));
        Assert.Throws<SonatryException>(() => store.Set("openai", new string('a', 16385)));
        Assert.Equal("fake-original", store.Get("openai"));
    }

    [Fact]
    public void CredentialReadRefusesSymlinkAndPublicPermissions()
    {
        if (OperatingSystem.IsWindows())
            return;

        using var temporary = new TemporaryDirectory();
        var directory = Path.Combine(temporary.Path, ".credentials");
        var store = new FileCredentialStore(directory);
        store.Set("openai", "fake-original");
        var file = Path.Combine(directory, "openai.secret");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        Assert.Equal("credential_permissions", Assert.Throws<SonatryException>(() => store.Get("openai")).Code);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.CreateSymbolicLink(Path.Combine(directory, "linked.secret"), file);
        Assert.Equal("unsafe_credential_store", Assert.Throws<SonatryException>(() => store.Get("linked")).Code);
        Assert.Equal(new[] { "openai" }, store.ListNames());
        Assert.True(store.Remove("linked"));
        Assert.Equal("fake-original", store.Get("openai"));
    }
}
