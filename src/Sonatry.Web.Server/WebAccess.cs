using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Sonatry.Server;

namespace Sonatry.Web.Server;

public sealed class WebAccess(AuthenticationStateProvider authentication, WebSessionStore sessions)
{
    public async Task<AccessIdentity> ActorAsync() => Identity((await authentication.GetAuthenticationStateAsync()).User, sessions);

    public static AccessIdentity Identity(ClaimsPrincipal principal, WebSessionStore sessions)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.Identity.AuthenticationType != WebUiPlugin.Scheme ||
            !long.TryParse(principal.FindFirstValue("sonatry:expires"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var expires) ||
            expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            throw new ServerException("unauthorized", "Войдите в Web UI заново.", 401);
        return sessions.Get(principal.FindFirstValue("sonatry:session")) ??
            throw new ServerException("unauthorized", "Войдите в Web UI заново.", 401);
    }

    public static string Error(Exception error) => ServerErrors.Map(error, "web").Problem.Message;
}
