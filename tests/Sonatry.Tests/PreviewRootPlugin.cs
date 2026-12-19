using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class PreviewRootPlugin : IHostPlugin
{
    public PluginDefinition Definition => new("preview-root", "audio-source", "Alternate preview root contract test", []);
    public void Register(IServiceCollection services, string id, PluginInstance instance, PluginContext context)
        => services.AddSingleton(new ModuleDescriptor(id, ModuleKind.Pipeline) { Consumes = [] });
}
