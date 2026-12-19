using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class CaptureRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/capture", (HttpContext c, ServerOperations o) => o.Capture(RequestSecurity.Identity(c), c.RequestAborted));
        api.MapPost("/capture/{sourceId}/permission", (HttpContext c, string sourceId, ServerOperations o) => o.RequestCapturePermission(RequestSecurity.Identity(c), sourceId, c.RequestAborted));
        api.MapPost("/capture/sessions", async (HttpContext c, CreateCaptureCommand command, ServerOperations o) =>
            Results.Json(await o.StartCapture(RequestSecurity.Identity(c), command, c.RequestAborted), ApiJson.Options, statusCode: 202));
    }
}
