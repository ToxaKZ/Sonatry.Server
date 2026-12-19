using Sonatry.Configuration;

namespace Sonatry.Client;

public interface IClientInterfacePlugin : IInterfacePlugin
{
    string IInterfacePlugin.InterfaceKind => "client";
    Task<int> RunAsync(string[] arguments);
}
