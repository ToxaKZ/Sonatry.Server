using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Sonatry.Server;

public static class SessionQueryRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/queries", (HttpContext context, ServerOperations operations) => operations.ListSessionQueries(RequestSecurity.Identity(context)));
        api.MapGet("/queries/{id}", (HttpContext context, ServerOperations operations, string id, Guid sessionId) =>
            operations.ReadSessionQueryAsync(RequestSecurity.Identity(context), id, sessionId, context.RequestAborted));
    }
}
