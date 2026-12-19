using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using Sonatry.Server;

namespace Sonatry.Mcp.Server;

public sealed class McpServerPlugin : IServerInterfacePlugin
{
    public string Id => "mcp";

    public void Register(IServiceCollection services, ServerOptions options)
    {
        services.AddHttpContextAccessor();
        var server = services.AddMcpServer()
            .WithHttpTransport(transport => transport.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<McpReadTools>()
            .WithListToolsHandler(McpDynamicTools.ListAsync)
            .WithCallToolHandler(McpDynamicTools.ReadAsync);
        if (options.McpControl)
            server.WithTools<McpControlTools>().WithTools<McpMeetingControlTools>().WithTools<McpConfigurationTools>()
                .WithTools<McpPreviewTools>();
    }

    public void Map(IEndpointRouteBuilder endpoints) => endpoints.MapMcp("/mcp");
}
