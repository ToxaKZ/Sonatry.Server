using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class ConfigurationRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/config", (HttpContext c, ServerOperations o) => o.Configuration(RequestSecurity.Identity(c)));
        api.MapPut("/config", (HttpContext c, ConfigurationUpdate input, ServerOperations o) => o.PutConfiguration(RequestSecurity.Identity(c), input));
        api.MapPost("/config/mutations", (HttpContext c, ConfigurationMutation input, ServerOperations o) => o.MutateConfiguration(RequestSecurity.Identity(c), input));
        api.MapPost("/config/reload", (HttpContext c, ServerOperations o) => o.Reload(RequestSecurity.Identity(c)));
        api.MapGet("/credentials", (HttpContext c, ServerOperations o) => o.Credentials(RequestSecurity.Identity(c)));
        api.MapPut("/credentials/{name}", (HttpContext c, string name, CredentialSetCommand input, ServerOperations o) =>
        { o.SetCredential(RequestSecurity.Identity(c), name, input.Value); return new { saved = name }; });
        api.MapDelete("/credentials/{name}", (HttpContext c, string name, ServerOperations o, bool confirmed = false) => new { name, removed = o.RemoveCredential(RequestSecurity.Identity(c), name, confirmed) });
    }
}
