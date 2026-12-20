using Sonatry.Composition;
using Microsoft.Extensions.DependencyInjection;

using Sonatry.Audio.Meter;
using Sonatry.Configuration;


using Sonatry.Net.Host;

using Xunit;

namespace Sonatry.Tests;

public sealed class ConfigurationAndExtensionTests
{
    [Fact]
    public void InstancesKeepIndependentSettingsAndConfigurationRoundTrips()
    {
        using var directory = new TemporaryDirectory(); var path = System.IO.Path.Combine(directory.Path, "config.json");
        var service = new ConfigurationService(path, BuiltInPlugins.Catalog);
        service.Initialize(BuiltInPlugins.Defaults());
        var meetingModel = service.Load().Plugins["llm-meeting"].Settings["model"];
        service.SetPlugin("llm-fast", "model", "fast-model");
        Assert.Equal(meetingModel, service.Load().Plugins["llm-meeting"].Settings["model"]);
        service.AddPlugin("my-provider", "openai-compatible"); service.EnablePlugin("my-provider", true);
        service.SetPlugin("my-provider", "model", "separate-model");
        service.SetPlugin("segment-translation", "providerId", "my-provider");
        service.AddProfile("translated"); service.SetProfile("translated", "postprocessors", "segment-translation");
        service.SetHost("activeProfile", "translated");
        var config = service.Load();
        Assert.Equal("translated", config.ActiveProfile);
        Assert.Equal("my-provider", config.Plugins["segment-translation"].Settings["providerId"]);
        Assert.Equal("fast-model", config.Plugins["llm-fast"].Settings["model"]);
        Assert.Throws<SonatryException>(() => service.SetPlugin("llm-fast", "rawApiKey", "forbidden-setting"));
        Assert.Throws<SonatryException>(() => service.SetPlugin("energy-vad", "rmsThreshold", "NaN"));
        Assert.Throws<SonatryException>(() => service.RemovePlugin("my-provider"));
    }

    [Fact]
    public async Task ExternalPluginAndPanelRegisterWithoutChangingHostOrCore()
    {
        using var directory = new TemporaryDirectory(); using var wav = new TemporaryWav();
        var config = TestConfig(); config.Plugins["custom-panel"] = new("test-panel", true, new());
        var catalog = new PluginCatalog(BuiltInPlugins.Catalog.Types.Values.Concat([new TestPlugin()]));
        await using var runtime = HostRuntime.Create(config, System.IO.Path.Combine(directory.Path, "config.json"), catalog);
        var session = runtime.Sessions.Start(new("Plugins", [new("audio", "metered-wav", wav.Path)], config.Profiles["local"]));
        await runtime.Sessions.WaitForCompletionAsync(session.Id);
        Assert.Equal(SessionState.Completed, session.Snapshot.State);
        Assert.Contains(runtime.Panels.List("session"), p => p.Id == "external-panel");
        var custom = await runtime.Panels.ReadAsync("external-panel", new("session", session.Id));
        Assert.Equal("External plugin content", custom.Content!.Blocks[0].Text);
        await Assert.ThrowsAsync<SonatryException>(() => runtime.Panels.InvokeAsync("external-panel", new("session", session.Id), "test", new Dictionary<string, string>(), false));
        await runtime.Panels.InvokeAsync("external-panel", new("session", session.Id), "test", new Dictionary<string, string>(), true);
        var meter = await runtime.Panels.ReadAsync("metered-wav.meter", new("session", session.Id));
        Assert.Contains(meter.Content!.Blocks, b => b.Kind == "line"); Assert.Contains(meter.Content.Blocks, b => b.Kind == "histogram");
        var reading = runtime.Services.GetRequiredKeyedService<AudioMeterStore>("metered-wav").Get(session.Id)["audio"][0];
        Assert.InRange(reading.RmsDbfs, -6.021, -6.020);
        Assert.Equal(16000, runtime.Services.GetRequiredKeyedService<AudioMeterStore>("metered-wav").Get(session.Id)["audio"].Sum(frame => frame.Histogram.Sum()));
    }

    [Fact]
    public async Task SlowOrFailedPostprocessingDoesNotBlockAsrAndKeepsOriginal()
    {
        using var directory = new TemporaryDirectory(); using var wav = new TemporaryWav(samples: 48000);
        var control = new PostControl(); var config = TestConfig();
        config.Plugins["slow"] = new("test-panel", true, new()); config.Plugins["failure"] = new("test-panel", true, new());
        config.Profiles["local"] = config.Profiles["local"] with { ChunkSeconds = 30, Postprocessors = ["slow", "failure"] };
        var catalog = new PluginCatalog(BuiltInPlugins.Catalog.Types.Values.Concat([new TestPlugin(control)]));
        await using var runtime = HostRuntime.Create(config, System.IO.Path.Combine(directory.Path, "config.json"), catalog);
        var session = runtime.Sessions.Start(new("Independent postprocessing", [new("audio", "metered-wav", Environment.GetEnvironmentVariable("SONATRY_TEST_WAV")!)], config.Profiles["local"]));
        await control.Started.Task.WaitAsync(TimeSpan.FromMinutes(2));
        await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SessionState.Completed, session.Snapshot.State); Assert.NotEmpty(session.Transcript);
        Assert.Contains(runtime.Postprocessing.States(session.Id), s => s.ProcessorId == "slow" && s.Status == "running");
        control.Continue.TrySetResult(); await runtime.Sessions.WaitForObserversAsync(session.Id).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains(runtime.Postprocessing.States(session.Id), s => s.ProcessorId == "failure" && s.Status == "failed");
        Assert.Contains(runtime.Postprocessing.States(session.Id), s => s.ProcessorId == "slow" && s.Status == "completed" && s.Processed == session.Transcript.Count);
        Assert.Equal(session.Transcript.Count, runtime.Artifacts.ListSessionArtifacts(session.Id, "slow").Count);
        Assert.Contains(session.Transcript, s => s.Text.Contains("country", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task DisabledArchiveLeavesInMemorySessionUsableAndReportsUnavailable()
    {
        using var directory = new TemporaryDirectory();
        var config = TestConfig();
        config.Plugins["sqlite"] = config.Plugins["sqlite"] with { Enabled = false };
        var catalog = new PluginCatalog(BuiltInPlugins.Catalog.Types.Values.Concat([new TestPlugin()]));
        await using var runtime = HostRuntime.Create(config, System.IO.Path.Combine(directory.Path, "config.json"), catalog);
        var session = runtime.Sessions.Start(new("Memory only", [new("audio", "wav", Environment.GetEnvironmentVariable("SONATRY_TEST_WAV")!)], config.Profiles["local"]));
        await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(SessionState.Completed, session.Snapshot.State);
        var transcript = runtime.Sessions.GetTranscript(session.Id);
        Assert.Equal(session.Id, transcript.Session.Id);
        Assert.Equal(session.Transcript, transcript.Segments);
        Assert.Contains(transcript.Segments, segment => segment.Text.Contains("country", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("archive_unavailable", Assert.Throws<SonatryException>(() => runtime.Archive).Code);
        Assert.Equal("artifact_store_unavailable", Assert.Throws<SonatryException>(() => runtime.Artifacts).Code);
    }

    [Fact]
    public async Task DisabledRecognizerAndCyclicPluginsFailBeforeAudioRead()
    {
        using var directory = new TemporaryDirectory(); var config = TestConfig();
        config.Plugins["whisper"] = config.Plugins["whisper"] with { Enabled = false };
        var catalog = new PluginCatalog(BuiltInPlugins.Catalog.Types.Values.Concat([new TestPlugin()]));
        await using var runtime = HostRuntime.Create(config, System.IO.Path.Combine(directory.Path, "config.json"), catalog);
        Assert.Equal("module_unavailable", Assert.Throws<SonatryException>(() => runtime.Sessions.Create(
            new("Missing module", [new("file", "wav", "not-opened")], config.Profiles["local"]))).Code);
        config.Plugins["metered-wav"].Settings["sourceId"] = "metered-wav";
        Assert.Equal("plugin_dependency_cycle", Assert.Throws<SonatryException>(() =>
            HostRuntime.Create(config, System.IO.Path.Combine(directory.Path, "config.json"), catalog)).Code);
    }
    private static HostConfiguration TestConfig()
    {
        var config = BuiltInPlugins.Defaults();
        config.Plugins["whisper"] = new("test-panel", true, new());
        return config;
    }
}
