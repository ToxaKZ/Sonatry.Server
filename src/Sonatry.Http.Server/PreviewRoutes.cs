using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class PreviewRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/previews", (HttpContext context, RecognitionPreviewCommand command, ServerOperations operations) =>
            operations.PreviewAsync(RequestSecurity.Identity(context), command.ImportId, command.Options, context.RequestAborted))
            .WithSummary("Run a draft recognition graph on a managed WAV excerpt; requires control and configure permissions.");
    }
}
