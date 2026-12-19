using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class MinimalRuntimeTestPlugin : IHostPlugin
{
    public PluginDefinition Definition => new("minimal-runtime", "processing", "Selected runtime contract test", []);
    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
    {
        services.AddSingleton<ISessionRequestTransform>(new TestAudioInputTransform());
        foreach (var (suffix, type, kind) in new[] { ("source", "wav", ModuleKind.AudioSource), ("segmenter", "fixed", ModuleKind.SpeechSegmenter), ("recognizer", "whisper", ModuleKind.SpeechRecognizer) })
            services.RegisterNativeModule(instanceId + "." + suffix, new(type, true, type == "whisper" ? new() { ["modelPath"] = Environment.GetEnvironmentVariable("SONATRY_TEST_MODEL") ?? "not-downloaded.bin" } : new()),
                new(type, "processing", "Native test metadata", type == "whisper" ? [new("modelPath", "Model")] : []), kind);
    }
}
