using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Sonatry.Server;

public static class OperationRoutes
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/operations", (HttpContext c, ServerOperationCatalog catalog) => catalog.List(RequestSecurity.Identity(c)));
        group.MapGet("/operations/{id}", (HttpContext c, string id, ServerOperationCatalog catalog) => catalog.Describe(RequestSecurity.Identity(c), id));
        group.MapPost("/operations/{id}/invoke", (HttpContext c, string id, OperationInvocation input, ServerOperationCatalog catalog) =>
            catalog.InvokeAsync(RequestSecurity.Identity(c), id, input, c.RequestAborted));
        group.MapGet("/downloads/{id:guid}", (HttpContext c, Guid id, ManagedDownloads downloads) =>
        {
            var file = downloads.Get(RequestSecurity.Identity(c), id);
            return Results.File(file.Path, file.Receipt.ContentType, file.Receipt.FileName, enableRangeProcessing: true);
        });
    }
}
