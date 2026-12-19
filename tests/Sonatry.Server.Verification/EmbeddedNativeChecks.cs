using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Audio.Meter;
using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Net;

namespace Sonatry.Server.Verification;

public static class EmbeddedNativeChecks
{
    public static async Task RunAsync(string workspace, string directory, Action<bool, string> check)
    {
        var wav = Path.Combine(workspace, ".local", "audio", "jfk.wav");
        var config = BuiltInPlugins.Defaults();
        foreach (var id in new[] { "energy-vad", "macos-microphone", "macos-system" }) config.Plugins[id] = config.Plugins[id] with { Enabled = false };
        config.Plugins["whisper"].Settings["modelPath"] = Path.Combine(workspace, ".local", "models", "ggml-base.bin");
        config.Plugins["sqlite"].Settings["databasePath"] = Path.Combine(directory, "live.db");
        var profile = config.Profiles["local"] with
        {
            Language = "en", Pipeline = new([new("source", "$source"), new("segmenter", "$segmenter"), new("asr", "$recognizer")],
                [new("source", "audio.frame", "segmenter", "audio.frame"), new("segmenter", "speech.segment", "asr", "speech.segment")],
                [new("asr", "transcript.segment"), new("source", "audio.frame", "archive.audio")])
        };
        await using (var runtime = HostRuntime.Create(config, Path.Combine(directory, "live.json"), BuiltInPlugins.Catalog))
        {
            var session = runtime.Sessions.Start(new("Binary live path", [new("audio", "metered-wav", wav)], profile));
            await runtime.Sessions.WaitForCompletionAsync(session.Id).WaitAsync(TimeSpan.FromMinutes(3));
            await runtime.Sessions.WaitForObserversAsync(session.Id);
            check(session.Snapshot.State == SessionState.Completed, "embedded named PCM output finishes with real Whisper");
            var retained = runtime.Archive.GetAudio(session.Id).Single();
            check(ReadPcm(wav).AsSpan().SequenceEqual(ReadPcm(retained.Path)),
                "Core binary PCM reaches native Data and re-exports identical audio samples");
            var meter = runtime.Services.GetRequiredKeyedService<AudioMeterStore>("metered-wav").Get(session.Id);
            check(meter["audio"].Length > 0 && meter["audio"].Any(reading => reading.PeakDbfs > -100),
                "meter module feeds real native signal measurements into the TUI panel store");
            var malformed = new SessionProfile { Pipeline = new(null!) };
            try { runtime.Sessions.Create(new("Invalid graph", [new("audio", "wav", wav)], malformed)); throw new InvalidOperationException("Malformed graph accepted."); }
            catch (SonatryException error) when (error.Code == "invalid_pipeline") { check(true, "malformed graph fails in the shared host boundary"); }
        }

        using var metadata = CoreEngine.Create(new EngineConfiguration(new Dictionary<string, CorePlugin>()));
        var pcm = metadata.Invoke("engine.types").EnumerateArray().Single(type => type.GetProperty("id").GetString() == "pcm");
        var catalog = new PluginCatalog([.. BuiltInPlugins.Catalog.Types.Values, new NativeProcessingPlugin(pcm)]);
        config.Plugins["stream"] = new("pcm", true, new());
        config.Plugins["sqlite"] = config.Plugins["sqlite"] with { Enabled = false };
        await using (var runtime = HostRuntime.Create(config, Path.Combine(directory, "failure.json"), catalog,
            (services, _) => services.AddSingleton<IAudioFrameObserver>(new ThrowingAudioObserver())))
        {
            var first = runtime.Sessions.Start(new("Failing PCM observer", [new("audio", "stream", "")], profile));
            var second = runtime.Sessions.Start(new("Independent WAV", [new("audio", "wav", wav)], new(Language: "en")));
            await first.WriteAudioFrameAsync("audio", 0, new float[1600]);
            await first.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            check(first.Snapshot.State == SessionState.Failed && first.Snapshot.Failure?.Code == "observer_failed", "audio observer failure preserves the original error");
            var native = runtime.Host.Invoke("session.snapshot", new() { ["sessionId"] = first.Id.ToString() });
            check(native.GetProperty("state").GetString() == "canceled", "audio observer failure cancels the native producer before completion");
            await second.Completion.WaitAsync(TimeSpan.FromMinutes(3));
            check(second.Snapshot.State == SessionState.Completed && second.Transcript.Count > 0, "audio observer failure leaves the second native session running");
            await runtime.Host.RemoveSessionAsync(first.Id);
            try { runtime.Host.Invoke("session.snapshot", new() { ["sessionId"] = first.Id.ToString() }); throw new InvalidOperationException("Native session was not reaped."); }
            catch (SonatryException error) when (error.Code == "not_found") { check(true, "closed failed session releases its native handle"); }
        }
    }
    internal static byte[] ReadPcm(string path)
    {
        using var input = new BinaryReader(File.OpenRead(path));
        input.BaseStream.Position = 12;
        while (input.BaseStream.Position + 8 <= input.BaseStream.Length)
        {
            var name = System.Text.Encoding.ASCII.GetString(input.ReadBytes(4));
            var size = input.ReadUInt32();
            if (name == "data") return input.ReadBytes(checked((int)size));
            input.BaseStream.Seek(size + (size & 1), SeekOrigin.Current);
        }
        throw new InvalidDataException("WAV fixture contains no PCM data chunk.");
    }

}
