using System.Text.Json;
using Sonatry.Application;

namespace Sonatry.Server;

public sealed class ServerOperationCatalog
{
    private readonly ServerWorkspace workspace;
    private readonly OperationCatalog builtIns;
    private readonly IServiceProvider services;

    public ServerOperationCatalog(ServerOperations operations, ManagedImports imports, ManagedDownloads downloads, IServiceProvider services)
    {
        workspace = operations.Workspace;
        this.services = services;
        var builder = new ServerOperationBuilder();
        SessionOperations.Register(builder, operations);
        FileOperations.Register(builder, operations, imports, downloads);
        builtIns = new(builder.Handlers);
    }

    public IReadOnlyList<OperationDefinition> List(AccessIdentity actor)
    {
        var registered = workspace.Control.Operations.List(actor.Permissions);
        var definitions = builtIns.List(actor.Permissions).Concat(registered).ToArray();
        if (registered.Any(d => builtIns.Contains(d.Id)))
            throw new SonatryException("duplicate_operation", "A plugin operation conflicts with a built-in operation ID.");
        return definitions.OrderBy(d => d.Category, StringComparer.Ordinal).ThenBy(d => d.Id, StringComparer.Ordinal).ToArray();
    }

    public OperationDefinition Describe(AccessIdentity actor, string id)
        => List(actor).FirstOrDefault(d => d.Id == id) ?? throw new SonatryException("not_found", "Operation is unavailable: " + id);

    public async Task<JsonElement> InvokeAsync(AccessIdentity actor, string id, OperationInvocation invocation, CancellationToken token = default)
    {
        // A module cannot shadow a built-in handler, including one hidden by this actor's permissions.
        var registered = workspace.Control.Operations.List(["read", "control", "configure"]);
        if (registered.Any(d => builtIns.Contains(d.Id)))
            throw new SonatryException("duplicate_operation", "A plugin operation conflicts with a built-in operation ID.");
        if (builtIns.Contains(id))
            return await builtIns.InvokeAsync(id, invocation, new(actor.Permissions, invocation.Confirmed, services) { Name = actor.Name }, token);
        return await workspace.Control.Operations.InvokeAsync(id, invocation, actor.Permissions, actor.Name, token);
    }
}
