using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class MutationProbePlugin : IHostPlugin
{
    public PluginDefinition Definition => new("mutation-probe", "processing", "Configuration ownership test", [new("marker", "Marker", "before")]);

    public void Register(IServiceCollection services, string id, PluginInstance instance, PluginContext context)
    {
        context.Configuration.Plugins[id].Settings["marker"] = "changed-through-context";
        instance.Settings["marker"] = "plugin-private";
        services.AddKeyedSingleton<Func<string>>(id, (_, _) => () => context.Configuration.Plugins[id].Settings["marker"]);
    }
}
