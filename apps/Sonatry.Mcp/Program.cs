using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sonatry.Client;

try
{
    var parsed = ServerConnectionOptions.Parse(args, "sonatry-host-read");
    if (parsed.Arguments.Length > 0) throw new ArgumentException("MCP bridge accepts only --server, --config and --token-credential/--token-env/--token-file.");
    var connection = parsed.Connection;
    var transport = new HttpClientTransport(new HttpClientTransportOptions
    {
        Name = "Sonatry existing host",
        Endpoint = new Uri(connection.Server, "mcp"),
        AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + connection.ResolveToken() }
    });
    await using var upstream = await McpClient.CreateAsync(transport);
    var builder = Host.CreateApplicationBuilder([]);
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.Services.AddMcpServer().WithStdioServerTransport()
        .WithListToolsHandler(async (request, token) => await upstream.ListToolsAsync(request.Params ?? new ListToolsRequestParams(), token))
        .WithCallToolHandler(async (request, token) => await upstream.CallToolAsync(request.Params ?? throw new ArgumentException("Tool parameters are required."), token));
    await builder.Build().RunAsync();
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Sonatry MCP bridge failed ({error.GetType().Name}). Check the server URL and stored host credential.");
    return 1;
}
