using System.Security.Cryptography;
using System.Text;
using Sonatry.Server;

namespace Sonatry.Web.Server;

public sealed class WebSessionStore(AccessTokenStore tokens)
{
    private readonly object gate = new();
    private readonly Dictionary<string, (string Name, byte[] Digest, DateTimeOffset Expires)> sessions = new(StringComparer.Ordinal);

    public string? Create(string? authorization, DateTimeOffset expires)
    {
        if (expires <= DateTimeOffset.UtcNow || tokens.Authenticate(authorization) is not { } actor) return null;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(authorization![7..]));
        lock (gate)
        {
            foreach (var expired in sessions.Where(pair => pair.Value.Expires <= DateTimeOffset.UtcNow).Select(pair => pair.Key).ToArray())
                sessions.Remove(expired);
            if (sessions.Count >= 1024) throw new ServerException("web_session_limit", "Слишком много активных Web-сессий. Выйдите из лишних сессий и повторите вход.", 429);
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            sessions.Add(id, (actor.Name, digest, expires));
            return id;
        }
    }

    public AccessIdentity? Get(string? id)
    {
        lock (gate)
        {
            if (id is null || !sessions.TryGetValue(id, out var session)) return null;
            var actor = session.Expires > DateTimeOffset.UtcNow ? tokens.AuthenticateDigest(session.Digest) : null;
            if (actor?.Name == session.Name) return actor;
            sessions.Remove(id);
            return null;
        }
    }

    public void Remove(string? id)
    {
        if (id is not null) lock (gate) sessions.Remove(id);
    }
}
