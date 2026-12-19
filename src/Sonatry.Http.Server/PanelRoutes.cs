using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class PanelRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/panels", (HttpContext c, ServerOperations o, string screen = "session") => o.Panels(RequestSecurity.Identity(c), screen));
        api.MapPost("/panels/read", (HttpContext c, PanelReadCommand command, ServerOperations o) => o.ReadPanels(RequestSecurity.Identity(c), command, c.RequestAborted));
        api.MapGet("/panels/{id}", (HttpContext c, string id, ServerOperations o, string screen = "session", Guid? sessionId = null) =>
            o.Panel(RequestSecurity.Identity(c), id, screen, sessionId, c.RequestAborted));
        api.MapPost("/panels/{id}/actions", async (HttpContext c, string id, PanelActionCommand input, ServerOperations o) =>
        { await o.PanelAction(RequestSecurity.Identity(c), id, input, c.RequestAborted); return new { invoked = input.ActionId }; });
    }
}
