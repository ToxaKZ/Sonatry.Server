using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sonatry.Server;

namespace Sonatry.Mcp.Server;

internal static class McpSessionQueries
{
    private static readonly JsonElement InputSchema = JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new { sessionId = new { type = "string", format = "uuid", description = "The session to read." } },
        required = new[] { "sessionId" },
        additionalProperties = false
    });

    public static ValueTask<ListToolsResult> ListAsync(RequestContext<ListToolsRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (operations, actor) = Resolve(request);
        var tools = new List<Tool>();
        if (actor.Permissions.Contains("read", StringComparer.Ordinal))
        {
            var builtIns = request.Server.ServerOptions.ToolCollection;
            foreach (var query in operations.ListSessionQueries(actor))
            {
                if (query.McpTool is not { } name || builtIns?.Any(tool => tool.ProtocolTool.Name == name) == true) continue;
                tools.Add(new Tool
                {
                    Name = name,
                    Description = query.Description,
                    InputSchema = InputSchema,
                    Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false }
                });
            }
        }
        return ValueTask.FromResult(new ListToolsResult { Tools = tools });
    }

    public static async ValueTask<CallToolResult> ReadAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        if (request.Params is not { Name: { Length: > 0 } name } input || input.Arguments is not { Count: 1 } arguments ||
            !arguments.TryGetValue("sessionId", out var value) || value.ValueKind != JsonValueKind.String || !value.TryGetGuid(out var sessionId))
            throw new McpProtocolException("Provide exactly one sessionId as a UUID.", McpErrorCode.InvalidParams);
        try
        {
            var text = await McpResults.ReadAsync(async () =>
            {
                var (operations, actor) = Resolve(request);
                return await operations.ReadSessionQueryToolAsync(actor, name, sessionId, cancellationToken);
            });
            return new CallToolResult { Content = [new TextContentBlock { Text = text }] };
        }
        catch (McpException error)
        {
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = error.Message }] };
        }
    }

    private static (ServerOperations Operations, AccessIdentity Actor) Resolve(MessageContext request)
    {
        var services = request.Services ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401);
        var http = services.GetRequiredService<IHttpContextAccessor>().HttpContext
            ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401);
        return (services.GetRequiredService<ServerOperations>(), RequestSecurity.Identity(http));
    }
}
