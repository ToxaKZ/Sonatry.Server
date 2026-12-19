using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Configuration;

namespace Sonatry.Tests;

public sealed class OperationTestPlugin : IHostPlugin
{
    public PluginDefinition Definition { get; } = new("operation-test", "test", "Test operation plugin", []);

    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
        => services.AddSingleton<IOperationHandler>(new JsonOperation<OperationTestInput, string>(
            "plugin." + instanceId + ".echo", "Echo", "Echo", "test", ["read"],
            (input, _, token) => { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(input.Text); }));
}
