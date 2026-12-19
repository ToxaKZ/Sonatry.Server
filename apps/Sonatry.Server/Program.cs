using Microsoft.AspNetCore.RateLimiting;
using Sonatry.Api;
using Sonatry.Composition;
using Sonatry.Http.Server;
using Sonatry.Mcp.Server;
using Sonatry.Server;
using Sonatry.Web.Server;
using Sonatry.Configuration;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;

try
{
    var options = ServerOptions.Parse(args);
    var settings = RuntimeComposition.Configuration(options.ConfigurationPath, typeof(IServerInterfacePlugin).Assembly);
    if (!File.Exists(settings.Path)) settings.Initialize(BuiltInPlugins.Defaults());
    var interfaceCatalog = new InterfacePluginCatalog<IServerInterfacePlugin>(
        [new HttpApiPlugin(), new McpServerPlugin(), new WebUiPlugin()], settings.ReadCatalog(), "server");
    var interfaceIds = interfaceCatalog.Ids
        .Concat(settings.ReadCatalog().Types.Values.Where(plugin => plugin.Definition.Roles.Contains("client", StringComparer.Ordinal))
            .Select(plugin => plugin.Definition.Type));
    await using var workspace = new ServerWorkspace(options, settings,
        configuration => RuntimeComposition.Create(configuration, settings.Path, settings.ReadCatalog()), interfaceIds);
    // Acquire archive ownership before job recovery can change persisted state.
    _ = workspace.Use(runtime => runtime.Sessions);
    var interfaces = workspace.ActiveInterfaces;
    var serverInterfaceIds = interfaceCatalog.Ids.ToHashSet(StringComparer.Ordinal);
    var clientBridgeEnabled = interfaces.Enabled.Any(pair => pair.Value && !serverInterfaceIds.Contains(pair.Key));
    // Public HTTP routes are registered once so they can be enabled while the server is running.
    var plugins = interfaceCatalog.Enabled(interfaces.SetEnabled("http", true));
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = [],
        WebRootPath = interfaces.Web ? Path.Combine(AppContext.BaseDirectory, "wwwroot") : null
    });
    if (interfaces.Web) builder.WebHost.UseStaticWebAssets();
    builder.WebHost.UseUrls(options.Url);
    builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = ManagedImports.MaximumBytes);
    builder.Configuration["AllowedHosts"] = "localhost;127.0.0.1;[::1]";
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.Services.ConfigureHttpJsonOptions(json =>
    {
        json.SerializerOptions.PropertyNamingPolicy = ApiJson.Options.PropertyNamingPolicy;
        json.SerializerOptions.Encoder = ApiJson.Options.Encoder;
        foreach (var converter in ApiJson.Options.Converters) json.SerializerOptions.Converters.Add(converter);
    });
    builder.Services.AddSingleton(options);
    builder.Services.AddSingleton<AccessTokenStore>();
    builder.Services.AddSingleton(workspace);
    builder.Services.AddSingleton<ManagedImports>();
    builder.Services.AddSingleton<ManagedDownloads>();
    builder.Services.AddSingleton<CommandLedger>();
    builder.Services.AddSingleton<AnalysisJobs>(_ => new(workspace.Control));
    builder.Services.AddSingleton<ServerOperations>();
    builder.Services.AddSingleton<ServerOperationCatalog>();
    builder.Services.AddRateLimiter(rate =>
    {
        rate.RejectionStatusCode = 429;
        rate.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ => RateLimitPartition.GetConcurrencyLimiter("local-host",
            _ => new ConcurrencyLimiterOptions { PermitLimit = 32, QueueLimit = 0 }));
    });
    foreach (var plugin in plugins) plugin.Register(builder.Services, options);
    await using var app = builder.Build();
    if (interfaces.Web) WebUiPlugin.Use(app);
    var access = app.Services.GetRequiredService<AccessTokenStore>();
    var jobs = app.Services.GetRequiredService<AnalysisJobs>();
    workspace.JobsBusy = () => jobs.Busy;
    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-Correlation-Id"] = context.TraceIdentifier;
        context.Response.Headers["X-Sonatry-Host"] = workspace.Id.ToString();
        try
        {
            if (interfaces.Web && WebUiPlugin.Owns(context.Request.Path)) { await next(); return; }
            if (!RequestSecurity.SafeOrigin(context.Request)) throw new ServerException("origin_denied", "Only same-origin loopback requests are allowed.", 403);
            var actor = access.Authenticate(context.Request.Headers.Authorization.FirstOrDefault()) ?? throw new ServerException("unauthorized", "A valid bearer token is required.", 401);
            context.Items[RequestSecurity.IdentityKey] = actor;
            var path = context.Request.Path;
            var clientPath = path.StartsWithSegments(ApiPaths.ClientPrefix, out var clientRoute);
            var publicPath = path.StartsWithSegments(ApiPaths.PublicPrefix, out var publicRoute);
            if (clientPath || publicPath)
            {
                if (context.Request.Headers.TryGetValue(ApiPaths.ClientHeader, out var clientInterface))
                {
                    if (clientInterface.Count != 1 || !ConfigurationStore.ValidId(clientInterface[0]) || serverInterfaceIds.Contains(clientInterface[0]!))
                        throw new ServerException("invalid_request", "Unknown Sonatry client interface.", 400);
                    var id = clientInterface[0]!;
                    if (!interfaces.IsEnabled(id))
                        throw new ServerException("interface_disabled", $"Интерфейс {id.ToUpperInvariant()} отключён.", 403);
                }
                else if (clientPath && clientBridgeEnabled)
                    throw new ServerException("invalid_request", "The Sonatry client interface header is required.", 400);
            }
            if (publicPath)
            {
                var lifetime = workspace.PublicHttpLifetime;
                if (lifetime.IsCancellationRequested)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                context.Items[RequestSecurity.PublicHttpLifetimeKey] = lifetime;
            }
            var route = clientPath && clientBridgeEnabled ? clientRoute : publicPath ? publicRoute : PathString.Empty;
            var maximum = route == "/imports" || path == "/transfers/v1/imports" ? ManagedImports.MaximumBytes :
                route.StartsWithSegments("/credentials") ? 32768 : 1048576;
            if (context.Request.ContentLength > maximum) throw new ServerException("request_too_large", "Request body exceeds the endpoint size limit.", 413);
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit) bodyLimit.MaxRequestBodySize = maximum;
            await next();
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (context.Response.HasStarted) { context.Abort(); return; }
            var mapped = ServerErrors.Map(error, context.TraceIdentifier);
            if (mapped.Status == 500) app.Logger.LogError("Host request failed ({ExceptionType}), correlation {CorrelationId}", error.GetType().Name, context.TraceIdentifier);
            context.Response.StatusCode = mapped.Status;
            if (mapped.Status == 401) context.Response.Headers.WWWAuthenticate = "Bearer";
            await context.Response.WriteAsJsonAsync(mapped.Problem, ApiJson.Options);
        }
    });
    app.UseRateLimiter();
    if (clientBridgeEnabled)
    {
        var bridge = app.MapGroup(ApiPaths.ClientPrefix).ExcludeFromDescription();
        bridge.MapGet(ApiPaths.ClientProbe, () => Results.NoContent());
        HttpApiRoutes.Map(bridge);
    }
    TransferRoutes.Map(app);
    if (interfaces.Web) app.MapStaticAssets();
    foreach (var plugin in plugins) plugin.Map(app);
    var httpEndpoint = interfaces.Http ? $" HTTP API: {ApiPaths.PublicPrefix}." : "";
    var mcpEndpoint = interfaces.Mcp ? " MCP: /mcp." : "";
    var webEndpoint = interfaces.Web ? " Web: /web." : "";
    Console.Error.WriteLine($"Sonatry host: {options.Url}.{httpEndpoint}{mcpEndpoint}{webEndpoint} Credentials: sonatry-host-owner / sonatry-host-read in the configured local credential store.");
    await app.RunAsync();
    return 0;
}
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
