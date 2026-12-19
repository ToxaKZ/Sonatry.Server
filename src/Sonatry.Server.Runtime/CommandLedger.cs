using Sonatry.Net.Host;
namespace Sonatry.Server;
public sealed class CommandLedger
{
    public const int MaximumCommands = HostCommandLedger.MaximumCommands;
    public static TimeSpan CompletedRetention => HostCommandLedger.CompletedRetention;
    public HostCommandLedger Shared { get; }
    public CommandLedger(ServerOptions options) : this(options, TimeProvider.System) { }
    public CommandLedger(ServerOptions options, TimeProvider time) => Shared = new(options.ConfigurationPath, time);
    public Guid Execute(string operation, string key, object payload, Func<Guid> create, Action? validate = null)
        => ExecuteAsync(operation, key, payload, () => Task.FromResult(create()), validate).GetAwaiter().GetResult();
    public async Task<Guid> ExecuteAsync(string operation, string key, object payload, Func<Task<Guid>> create, Action? validate = null)
    {
        try { return await Shared.ExecuteAsync(operation, key, payload, create, validate); }
        catch (SonatryException error) when (error.Code is "command_ledger_full" or "idempotency_conflict" or "command_outcome_unknown")
        { throw new ServerException(error.Code, error.Message, 409); }
    }
}
