using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class TransferRoutes
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var transfers = endpoints.MapGroup("/transfers/v1").ExcludeFromDescription();
        transfers.MapPost("/imports", async (HttpContext c, ManagedImports imports) =>
        {
            RequestSecurity.Identity(c).Require("control");
            if (c.Request.ContentType?.Split(';')[0] is not ("audio/wav" or "audio/x-wav" or "application/octet-stream"))
                throw new ServerException("unsupported_media_type", "Upload a raw WAV body with Content-Type audio/wav.", 415);
            return Results.Json(await imports.SaveAsync(c.Request.Body, c.Request.Headers["X-File-Name"].FirstOrDefault() ?? "audio.wav", c.Request.ContentLength, c.RequestAborted), ApiJson.Options, statusCode: 201);
        });
        transfers.MapGet("/downloads/{id:guid}", (HttpContext c, Guid id, ManagedDownloads downloads) =>
        {
            var file = downloads.Get(RequestSecurity.Identity(c), id);
            return Results.File(file.Path, file.Receipt.ContentType, file.Receipt.FileName, enableRangeProcessing: true);
        });
        transfers.MapGet("/sessions/{id:guid}/events", (HttpContext c, Guid id, ServerOperations o, long after = 0)
            => SessionEvents.WriteAsync(c, o.LiveSession(RequestSecurity.Identity(c), id), after));
    }
}
