using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class MinimalRuntimeTestPlugin : IHostPlugin
{
    public PluginDefinition Definition => new("minimal-runtime", "processing", "Selected runtime contract test", []);
    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
    {
        services.AddSingleton<ISessionRequestTransform>(new TestAudioInputTransform());
        services.RegisterNativeModule(instanceId + ".source", new("wav", true, new()),
            new("wav", "processing", "Native test metadata", []), ModuleKind.AudioSource);
        services.RegisterNativeModule(instanceId + ".segmenter", new("fixed", true, new()),
            new("fixed", "processing", "Native test metadata", []), ModuleKind.SpeechSegmenter);
        TestPlugin.RegisterRecognizer(services, instanceId + ".recognizer");
    }
}
