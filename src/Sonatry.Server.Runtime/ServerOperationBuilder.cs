using Sonatry.Application;

namespace Sonatry.Server;

internal sealed class ServerOperationBuilder
{
    public List<IOperationHandler> Handlers { get; } = [];

    public void Add<TInput, TOutput>(string id, string title, string category, IReadOnlyList<string> permissions,
        Func<TInput, AccessIdentity, TOutput> invoke, bool confirmed = false, bool sensitive = false, string? revisionField = null,
        string? description = null, bool longRunning = false)
        => Handlers.Add(new JsonOperation<TInput, TOutput>(id, title, description ?? title, category, permissions,
            (input, context, _) => ValueTask.FromResult(invoke(input, new(context.Name, context.Permissions))),
            confirmed, sensitive, longRunning, revisionField: revisionField));

    public void AddAsync<TInput, TOutput>(string id, string title, string category, IReadOnlyList<string> permissions,
        Func<TInput, AccessIdentity, CancellationToken, Task<TOutput>> invoke, bool confirmed = false, bool longRunning = false,
        string? description = null, string? revisionField = null)
        => Handlers.Add(new JsonOperation<TInput, TOutput>(id, title, description ?? title, category, permissions,
            async (input, context, token) => await invoke(input, new(context.Name, context.Permissions), token),
            requiresConfirmation: confirmed, longRunning: longRunning, revisionField: revisionField));

    public void AddConfirmed<TInput, TOutput>(string id, string title, string category, IReadOnlyList<string> permissions,
        Func<TInput, AccessIdentity, bool, TOutput> invoke)
        => Handlers.Add(new JsonOperation<TInput, TOutput>(id, title, title, category, permissions,
            (input, context, _) => ValueTask.FromResult(invoke(input, new(context.Name, context.Permissions), context.Confirmed)),
            requiresConfirmation: true));

    public void AddConfirmedAsync<TInput, TOutput>(string id, string title, string category, IReadOnlyList<string> permissions,
        Func<TInput, AccessIdentity, bool, CancellationToken, Task<TOutput>> invoke)
        => Handlers.Add(new JsonOperation<TInput, TOutput>(id, title, title, category, permissions,
            async (input, context, token) => await invoke(input, new(context.Name, context.Permissions), context.Confirmed, token),
            requiresConfirmation: true));
}
