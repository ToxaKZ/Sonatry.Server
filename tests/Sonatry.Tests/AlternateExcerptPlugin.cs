using Microsoft.Extensions.DependencyInjection;
using Sonatry.Audio.Wav;
using Sonatry.Configuration;

namespace Sonatry.Tests;

public sealed class AlternateExcerptPlugin : IHostPlugin
{
    public PluginDefinition Definition { get; } = new("alternate-file", "audio-source", "External excerpt source", []);

    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
    {
        services.RegisterNativeModule(instanceId, new("wav", true, new()), Definition, ModuleKind.AudioSource);
        services.AddKeyedSingleton<IAudioExcerptProvider, WavExcerptProvider>(instanceId);
    }
}
