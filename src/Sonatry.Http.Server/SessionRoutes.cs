using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class SessionRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/capabilities", (HttpContext c, ServerOperations operations) => operations.Capabilities(RequestSecurity.Identity(c)))
            .WithSummary("Host capabilities; requires read permission.");
        api.MapPost("/imports", async (HttpContext c, ServerOperations operations, ManagedImports imports) =>
        {
            RequestSecurity.Identity(c).Require("control");
            if (c.Request.ContentType?.Split(';')[0] is not ("audio/wav" or "audio/x-wav" or "application/octet-stream"))
                throw new ServerException("unsupported_media_type", "Upload a raw WAV body with Content-Type audio/wav.", 415);
            var name = Uri.UnescapeDataString(c.Request.Headers["X-File-Name"].FirstOrDefault() ?? "audio.wav");
            return Results.Json(await imports.SaveAsync(c.Request.Body, name, c.Request.ContentLength, c.RequestAborted), ApiJson.Options, statusCode: 201);
        }).WithSummary("Managed WAV import, maximum 100 MiB; requires control permission.");
        api.MapGet("/sessions", (HttpContext c, ServerOperations o) => o.Sessions(RequestSecurity.Identity(c)));
        api.MapPost("/sessions", (HttpContext c, CreateSessionCommand command, ServerOperations o) =>
            Results.Json(o.CreateSession(RequestSecurity.Identity(c), command), ApiJson.Options, statusCode: 202));
        api.MapGet("/sessions/{id:guid}", (HttpContext c, Guid id, ServerOperations o) => o.Session(RequestSecurity.Identity(c), id));
        api.MapPost("/sessions/{id:guid}/cancel", (HttpContext c, Guid id, ServerOperations o, bool confirmed = false) => o.CancelSessionAsync(RequestSecurity.Identity(c), id, confirmed));
        api.MapPost("/sessions/{id:guid}/stop", (HttpContext c, Guid id, ServerOperations o) => o.StopSessionAsync(RequestSecurity.Identity(c), id));
        api.MapGet("/sessions/{id:guid}/transcript", (HttpContext c, Guid id, ServerOperations o, int offset = 0, int limit = 50) => o.Transcript(RequestSecurity.Identity(c), id, offset, limit));
        api.MapGet("/sessions/{id:guid}/segments/{segmentId:guid}", (HttpContext c, Guid id, Guid segmentId, ServerOperations o, int textOffset = 0, int maxCharacters = 4000) => o.Excerpt(RequestSecurity.Identity(c), id, segmentId, textOffset, maxCharacters));
        api.MapGet("/sessions/{id:guid}/events", async (HttpContext c, Guid id, ServerOperations o, long after = 0) =>
        {
            var header = c.Request.Headers["Last-Event-ID"].FirstOrDefault();
            if (header is not null && !long.TryParse(header, out after)) throw new ArgumentException("Last-Event-ID must be a session sequence number.");
            await SessionEvents.WriteAsync(c, o.LiveSession(RequestSecurity.Identity(c), id), after);
        }).WithSummary("Bounded SSE replay (256 events); reconnect gaps return snapshot_required. Disconnecting does not cancel the session.");
        api.MapGet("/sessions/{id:guid}/postprocessing", (HttpContext c, Guid id, ServerOperations o) => o.Postprocessing(RequestSecurity.Identity(c), id));
        api.MapGet("/sessions/{id:guid}/artifacts", (HttpContext c, Guid id, string kind, ServerOperations o, int offset = 0, int limit = 10) => o.Artifacts(RequestSecurity.Identity(c), id, kind, offset, limit));
        api.MapPost("/sessions/{id:guid}/artifacts/query", (HttpContext c, Guid id, ArtifactSourcesQuery query, ServerOperations o) =>
            o.ArtifactsForSources(RequestSecurity.Identity(c), id, query.Kind, query.Sources));
    }
}
