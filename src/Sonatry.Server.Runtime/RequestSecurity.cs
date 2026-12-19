using Microsoft.AspNetCore.Http;

namespace Sonatry.Server;

public static class RequestSecurity
{
    public const string IdentityKey = "Sonatry.Identity";
    public static readonly object PublicHttpLifetimeKey = new();
    public static AccessIdentity Identity(HttpContext context) => context.Items[IdentityKey] as AccessIdentity
        ?? throw new ServerException("unauthorized", "A valid bearer token is required.", 401);
    public static bool SafeOrigin(HttpRequest request)
    {
        if (!IsLoopbackHost(request.Host.Host)) return false;
        if (!request.Headers.TryGetValue("Origin", out var values)) return true;
        return values.Count == 1 && Uri.TryCreate(values[0], UriKind.Absolute, out var origin) && origin.IsLoopback &&
            string.Equals(origin.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase) && origin.Scheme == request.Scheme;
    }
    private static bool IsLoopbackHost(string host) => host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        System.Net.IPAddress.TryParse(host.Trim('[', ']'), out var address) && System.Net.IPAddress.IsLoopback(address);
}
