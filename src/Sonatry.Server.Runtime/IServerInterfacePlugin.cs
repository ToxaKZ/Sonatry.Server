using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;

namespace Sonatry.Server;

public interface IServerInterfacePlugin : IInterfacePlugin
{
    string IInterfacePlugin.InterfaceKind => "server";
    void Register(IServiceCollection services, ServerOptions options);
    void Map(IEndpointRouteBuilder endpoints);
}
