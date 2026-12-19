using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Server;

namespace Sonatry.Tests;

public sealed class SixthServerInterfacePlugin : IServerInterfacePlugin
{
    public string Id => "sixth";
    public void Register(IServiceCollection services, ServerOptions options) { }
    public void Map(IEndpointRouteBuilder endpoints) => endpoints.MapGet("/sixth/health", () => "sixth");
}
