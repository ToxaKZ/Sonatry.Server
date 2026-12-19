using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Configuration;

namespace Sonatry.Tests;

internal sealed class CleanupFailurePlugin : IHostPlugin
{
    public PluginDefinition Definition => new("cleanup-failure", "processing", "Synthetic cleanup failure", []);
    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
        => services.AddSingleton<ISessionObserver, ThrowingCleanupObserver>();
}
