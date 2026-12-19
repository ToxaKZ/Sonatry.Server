using Sonatry.Client;

namespace Sonatry.Tests;

public sealed class SixthClientInterfacePlugin : IClientInterfacePlugin
{
    public string Id => "sixth-client";
    public Task<int> RunAsync(string[] arguments) => Task.FromResult(arguments.Length);
}
