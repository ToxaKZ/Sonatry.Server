using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;
using Sonatry.Api;

namespace Sonatry.Server;

[McpServerToolType]
public sealed class McpConfigurationTools(ServerOperations operations, IHttpContextAccessor http)
{
    private AccessIdentity Actor => RequestSecurity.Identity(http.HttpContext ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401));

    [McpServerTool(Name = "sonatry_config", ReadOnly = true, OpenWorld = false), Description("Read saved settings, plugin schemas, and active interfaces. Requires configure permission.")]
    public string Configuration() => McpResults.Read(() => operations.Configuration(Actor));

    [McpServerTool(Name = "sonatry_config_mutate", ReadOnly = false, OpenWorld = false), Description("Save a configuration change using addPlugin, setPlugin, enablePlugin, removePlugin, addProfile, setProfile, setHost, or enableInterface. Apply plugin and profile changes with sonatry_config_reload. HTTP takes effect immediately. Other interface changes take effect after server restart. Requires configure permission.")]
    public string Mutate(ConfigurationMutation mutation) => McpResults.Read(() =>
    {
        ArgumentNullException.ThrowIfNull(mutation);
        var snapshot = operations.MutateConfiguration(Actor, mutation);
        return new { saved = mutation.Operation, snapshot.PendingReload, snapshot.ActiveInterfaces };
    });

    [McpServerTool(Name = "sonatry_config_reload", ReadOnly = false, OpenWorld = false), Description("Apply saved plugin and profile settings once active sessions and jobs have finished. Requires configure permission.")]
    public Task<string> Reload() => McpResults.ReadAsync(async () =>
    {
        var snapshot = await operations.Reload(Actor);
        return new { snapshot.PendingReload, snapshot.ActiveInterfaces };
    });

    [McpServerTool(Name = "sonatry_credential_names", ReadOnly = true, OpenWorld = false), Description("List credential references available for plugin settings. Requires configure permission.")]
    public string CredentialNames() => McpResults.Read(() => operations.Credentials(Actor));
}
