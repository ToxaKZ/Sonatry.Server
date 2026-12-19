using Sonatry.Net.Host;
using Sonatry.Api;
using Sonatry.Configuration;

namespace Sonatry.Server;

internal static class SessionOperations
{
    public static void Register(ServerOperationBuilder b, ServerOperations o)
    {
        b.Add<EventsOperationInput, TransferEndpoint>("sessions.events", "Поток событий сессии", "sessions", ["read"], (i, a) =>
        {
            _ = o.LiveSession(a, i.SessionId);
            if (i.After < 0) throw new ArgumentException("After must be nonnegative.");
            return new("GET", o.Workspace.Options.Url + "/transfers/v1/sessions/" + i.SessionId + "/events?after=" + i.After, "text/event-stream", 0,
                "Bounded session-event replay. Use bearer authentication; a gap requires a fresh snapshot.");
        });
    }
}
