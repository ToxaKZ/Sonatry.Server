using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Sonatry.Api;
using Sonatry.Server;

namespace Sonatry.Http.Server;

public sealed class HttpApiPlugin : IServerInterfacePlugin
{
    public string Id => "http";

    public void Register(IServiceCollection services, ServerOptions options)
    {
        services.AddOpenApi(openapi => openapi.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "Sonatry host token. read for queries, control for processing and notes, configure for plugins and credentials."
            };
            document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
            return Task.CompletedTask;
        }));
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        HttpApiRoutes.Map(endpoints.MapGroup(ApiPaths.PublicPrefix));
        endpoints.MapOpenApi(ApiPaths.PublicPrefix + "/openapi.json");
    }
}
