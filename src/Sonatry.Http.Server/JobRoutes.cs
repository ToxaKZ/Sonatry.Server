using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class JobRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/analysis/jobs", (HttpContext c, AnalysisCommand input, ServerOperations o) => Results.Json(o.StartAnalysis(RequestSecurity.Identity(c), input), ApiJson.Options, statusCode: 202));
        api.MapGet("/jobs", (HttpContext c, ServerOperations o, int offset = 0, int limit = 50) => o.Jobs(RequestSecurity.Identity(c), offset, limit));
        api.MapGet("/jobs/{id:guid}", (HttpContext c, Guid id, ServerOperations o) => o.Job(RequestSecurity.Identity(c), id));
        api.MapPost("/jobs/{id:guid}/cancel", (HttpContext c, Guid id, ServerOperations o, bool confirmed = false) => o.CancelJob(RequestSecurity.Identity(c), id, confirmed));
        api.MapGet("/sessions/{id:guid}/analysis", (HttpContext c, Guid id, ServerOperations o) => o.Analysis(RequestSecurity.Identity(c), id));
    }
}
