using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sonatry.Server;

namespace Sonatry.Mcp.Server;

internal static class McpDynamicTools
{
    public static async ValueTask<ListToolsResult> ListAsync(RequestContext<ListToolsRequestParams> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (catalog, actor, control) = Resolve(request);
        var builtInNames = request.Server.ServerOptions.ToolCollection?.Select(tool => tool.ProtocolTool.Name).ToHashSet(StringComparer.Ordinal) ?? [];
        var tools = new List<Tool>();
        foreach (var definition in catalog.List(actor).Where(definition => McpOperationTools.Available(definition, actor, control)))
        {
            var tool = McpOperationTools.Describe(definition);
            if (!builtInNames.Add(tool.Name))
                throw new ServerException("operation_tool_collision", "An operation tool name conflicts with a built-in MCP tool.", 409);
            tools.Add(tool);
        }
        var queries = await McpSessionQueries.ListAsync(request, cancellationToken);
        foreach (var tool in queries.Tools)
            if (!tool.Name.StartsWith(McpOperationTools.Prefix, StringComparison.Ordinal) && builtInNames.Add(tool.Name)) tools.Add(tool);
        return new ListToolsResult { Tools = tools };
    }

    public static async ValueTask<CallToolResult> ReadAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        if (request.Params?.Name is not { } name || !name.StartsWith(McpOperationTools.Prefix, StringComparison.Ordinal))
            return await McpSessionQueries.ReadAsync(request, cancellationToken);
        try
        {
            var (catalog, actor, control) = Resolve(request);
            var definition = catalog.List(actor).FirstOrDefault(operation => McpOperationTools.Name(operation.Id) == name)
                ?? throw new SonatryException("not_found", "The operation tool is unavailable.");
            if (!McpOperationTools.Available(definition, actor, control))
                throw new ServerException("forbidden", "MCP control is disabled for this operation.", 403);
            if (definition.SensitiveInput)
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = McpOperationTools.TrustedInputMessage }] };
            var invocation = McpOperationTools.Parse(request.Params.Arguments);
            var text = await McpResults.ReadAsync(async () => await catalog.InvokeAsync(actor, definition.Id, invocation, cancellationToken));
            return new CallToolResult { Content = [new TextContentBlock { Text = text }] };
        }
        catch (Exception error) when (error is SonatryException or ServerException or McpException)
        {
            var message = error is McpException ? error.Message : ErrorMessage(error);
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
        }
    }

    private static string ErrorMessage(Exception error)
    {
        var mapped = ServerErrors.Map(error, Guid.NewGuid().ToString("N"));
        return mapped.Problem.Code + ": " + mapped.Problem.Message;
    }

    private static (ServerOperationCatalog Catalog, AccessIdentity Actor, bool ControlEnabled) Resolve(MessageContext request)
    {
        var services = request.Services ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401);
        var http = services.GetRequiredService<IHttpContextAccessor>().HttpContext
            ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401);
        return (services.GetRequiredService<ServerOperationCatalog>(), RequestSecurity.Identity(http), services.GetRequiredService<ServerOptions>().McpControl);
    }
}
