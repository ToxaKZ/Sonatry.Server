using Sonatry.Composition;
using System.Net;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class RecognitionPreviewTests
{
    private static PluginCatalog Catalog(params IHostPlugin[] plugins)
        => new(BuiltInPlugins.Catalog.Types.Values.Concat([new TestPlugin(), .. plugins]));

    private static HostConfiguration Configuration()
    {
        var config = BuiltInPlugins.Defaults();
        config.Plugins["whisper"] = new("test-panel", true, new());
        return config;
    }



    [Fact]
    public async Task PreviewRejectsLiveAndCustomRootsBeforeReadingTheInput()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration();
        var catalog = Catalog(new PreviewRootPlugin());
        ConfigurationStore.Save(path, config);
        var service = new RecognitionPreviewService(path, () => catalog);

        var live = ConfigurationStore.Snapshot(config) with { FileSourceId = "macos-microphone" };
        var liveError = await Assert.ThrowsAsync<SonatryException>(() => service.RunAsync("not-opened.wav", new(live, "local")));
        Assert.Equal("preview_source_unavailable", liveError.Code);

        config.Plugins["generator"] = new("preview-root", true, new());
        config.Profiles["local"] = config.Profiles["local"] with
        {
            Pipeline = new([new("source", "generator")])
        };
        var graphError = await Assert.ThrowsAsync<SonatryException>(() => service.RunAsync("not-opened.wav", new(config, "local")));
        Assert.Equal("preview_source_unavailable", graphError.Code);
        Assert.False(File.Exists(directory.Database));
    }

    [Fact]
    public async Task PreviewUsesAnExternalSourcesDeclaredExcerptCapability()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav(samples: 64000);
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration() with { FileSourceId = "external-file" };
        config.Plugins["external-file"] = new("alternate-file", true, new());
        var catalog = Catalog(new AlternateExcerptPlugin());
        ConfigurationStore.Save(path, config);

        var result = await new RecognitionPreviewService(path, () => catalog)
            .RunAsync(wav.Path, new(config, "local", 0.5, 1));

        Assert.Equal(SessionState.Completed, result.Transcript.Session.State);
        Assert.Equal(1, result.ActualDurationSeconds);
        Assert.Equal(TimeSpan.FromSeconds(0.5), Assert.Single(result.Transcript.Session.Tracks).Offset);
        Assert.False(File.Exists(directory.Database));
    }

    [Fact]
    public async Task MeteredLiveInputIsRejectedBeforeOpeningADevice()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration() with { FileSourceId = "live-meter" };
        config.Plugins["live-meter"] = new("audio-meter", true, new() { ["sourceId"] = "macos-microphone" });
        var catalog = Catalog();
        ConfigurationStore.Save(path, config);

        var error = await Assert.ThrowsAsync<SonatryException>(() =>
            new RecognitionPreviewService(path, () => catalog).RunAsync("not-opened.wav", new(config, "local")));

        Assert.Equal("preview_source_unavailable", error.Code);
        Assert.False(File.Exists(directory.Database));
    }



    [Fact]
    public async Task SavingAPreviewRejectsModifiedCandidatesAndChangedWorkingSettings()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav();
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration();
        var catalog = Catalog();
        ConfigurationStore.Save(path, config);
        var settings = new ConfigurationService(path, catalog);
        var service = new RecognitionPreviewService(path, () => catalog);
        config.Profiles["local"] = config.Profiles["local"] with { Language = "ru" };
        var tested = await service.RunAsync(wav.Path, new(config, "local"));
        settings.SetProfile("local", "language", "en");
        var conflict = Assert.Throws<SonatryException>(() => settings.SavePreview(tested));
        Assert.Equal("revision_conflict", conflict.Code);
        Assert.Equal("en", settings.Load().Profiles["local"].Language);

        tested.Options.Configuration.Profiles["local"] = tested.Options.Configuration.Profiles["local"] with { ChunkSeconds = 1 };
        var modified = Assert.Throws<SonatryException>(() => settings.SavePreview(tested));
        Assert.Equal("preview_changed", modified.Code);
    }

    [Fact]
    public async Task ASuccessfulUnchangedPreviewCanBeSavedExplicitly()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav();
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration();
        var catalog = Catalog();
        ConfigurationStore.Save(path, config);
        var settings = new ConfigurationService(path, catalog);
        config.Profiles["local"] = config.Profiles["local"] with { Language = "ru" };
        var result = await new RecognitionPreviewService(path, () => catalog).RunAsync(wav.Path, new(config, "local"));
        Assert.NotEqual("ru", settings.Load().Profiles["local"].Language);
        settings.SavePreview(result);
        Assert.Equal("ru", settings.Load().Profiles["local"].Language);
    }

    [Fact]
    public async Task InvalidClientRangesFailBeforeOpeningOrUploadingAudio()
    {
        using var http = new HttpClient(new StubHttpHandler(_ => throw new InvalidOperationException("No HTTP request is expected.")));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-token");
        var error = await Assert.ThrowsAsync<SonatryException>(() =>
            client.PreviewAsync("not-opened.wav", new(Configuration(), "local", DurationSeconds: double.PositiveInfinity)));
        Assert.Equal("invalid_preview_range", error.Code);
    }

    [Fact]
    public async Task OnlyOneCandidateCanCommitAgainstTheSameWorkingRevision()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var original = Configuration();
        ConfigurationStore.Save(path, original);
        var revision = ConfigurationStore.Revision(original);
        var first = ConfigurationStore.Snapshot(original) with { ScopeId = "first" };
        var second = ConfigurationStore.Snapshot(original) with { ScopeId = "second" };
        using var start = new ManualResetEventSlim();
        Task<bool> Commit(HostConfiguration candidate) => Task.Run(() =>
        {
            start.Wait();
            try { new ConfigurationService(path, Catalog()).SaveDraft(candidate, revision); return true; }
            catch (SonatryException error) when (error.Code is "configuration_busy" or "revision_conflict") { return false; }
        });
        var pending = new[] { Commit(first), Commit(second) };
        start.Set();
        var committed = await Task.WhenAll(pending);
        Assert.Equal(1, committed.Count(success => success));
        Assert.Equal(committed[0] ? "first" : "second", ConfigurationStore.Load(path).ScopeId);
    }

    [Fact]
    public void MalformedResultsCannotBeSaved()
    {
        var result = new RecognitionPreviewResult(Guid.NewGuid(), DateTimeOffset.UtcNow, "", "", null!, 0, 0, null!);
        Assert.Equal("invalid_preview", Assert.Throws<SonatryException>(result.ValidateForSave).Code);
    }

    [Fact]
    public async Task AnOlderServerCannotReceiveAnUnguardedPreviewSave()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav();
        var path = Path.Combine(directory.Path, "config.json");
        var config = Configuration();
        ConfigurationStore.Save(path, config);
        var result = await new RecognitionPreviewService(path, () => Catalog()).RunAsync(wav.Path, new(config, "local"));
        using var http = new HttpClient(new StubHttpHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.EndsWith("/config", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"configuration":null,"pluginTypes":[],"pendingReload":false}""")
            });
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-token");
        var error = await Assert.ThrowsAsync<SonatryException>(() => client.SavePreviewAsync(result));
        Assert.Equal("unsupported", error.Code);
    }
}
