using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;
using Sonatry.Notes;

namespace Sonatry.Tests;

public sealed class ExternalNotesObserverPlugin : IHostPlugin
{
    public PluginDefinition Definition => new("external-notes-observer", "meeting-observer", "External Notes observer", []);

    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
        => services.AddSingleton<IMeetingAnalysisObserver, ExternalNotesObserver>();
}
