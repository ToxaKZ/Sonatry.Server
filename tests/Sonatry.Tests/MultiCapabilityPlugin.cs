using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class MultiCapabilityPlugin : IHostPlugin
{
    public PluginDefinition Definition => new("multi-stage", "processing", "A configurable processing module", [])
    { Capabilities = ["audio-source", "segmenter", "recognizer"] };

    public void Register(IServiceCollection services, string id, PluginInstance instance, PluginContext context)
    {
        services.AddSingleton(new ModuleDescriptor(id, ModuleKind.AudioSource));
        services.AddSingleton(new ModuleDescriptor(id, ModuleKind.SpeechSegmenter));
        services.AddSingleton(new ModuleDescriptor(id, ModuleKind.SpeechRecognizer));
    }
}
