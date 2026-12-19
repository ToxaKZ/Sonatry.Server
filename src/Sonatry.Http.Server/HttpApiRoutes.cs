using Microsoft.AspNetCore.Routing;
using Sonatry.Server;

namespace Sonatry.Http.Server;

public static class HttpApiRoutes
{
    public static void Map(RouteGroupBuilder group)
    {
        SessionRoutes.Map(group);
        ArchiveRoutes.Map(group);
        ConfigurationRoutes.Map(group);
        PanelRoutes.Map(group);
        SessionQueryRoutes.Map(group);
        JobRoutes.Map(group);
        CaptureRoutes.Map(group);
        PreviewRoutes.Map(group);
        OperationRoutes.Map(group);
    }
}
