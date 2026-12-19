using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Net.Host;

namespace Sonatry.Server;

/// Server interface state around the shared embedded control service.
public sealed class ServerWorkspace : IAsyncDisposable
{
    private readonly object sync = new();
    private readonly InterfaceSettings startupInterfaces;
    private CancellationTokenSource? publicHttpLifetime;
    public HostControlService Control { get; }
    public Guid Id => Control.Id;
    public ConfigurationService Settings => Control.Settings;
    public ServerOptions Options { get; }
    public RecognitionPreviewService Preview => Control.Preview;
    public Func<bool>? JobsBusy { get => Control.AdditionalBusy; set => Control.AdditionalBusy = value; }
    public InterfaceSettings ActiveInterfaces { get { lock (sync) return startupInterfaces with { Http = publicHttpLifetime is not null }; } }
    public CancellationToken PublicHttpLifetime { get { lock (sync) return publicHttpLifetime?.Token ?? new CancellationToken(canceled: true); } }

    public ServerWorkspace(ServerOptions options, ConfigurationService settings,
        Func<HostConfiguration, HostRuntime> createRuntime, IEnumerable<string>? availableInterfaceIds = null)
    {
        Options = options;
        var ids = availableInterfaceIds?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var configuration = settings.Load();
        startupInterfaces = InterfaceSettings.From(configuration, options.McpControl).Include(ids);
        Control = new(createRuntime(configuration), settings, createRuntime, new()
        {
            ActiveInterfaces = () => ActiveInterfaces,
            ConfigurationChanged = config => SetPublicHttp(config.Interfaces?.Http == true),
            AvailableInterfaces = ids,
            McpControlEnabled = options.McpControl,
            MaximumImportBytes = ManagedImports.MaximumBytes,
            Unsupported = ["network audio upload streaming", "external automation actions", "unbounded event replay"],
            MapJobFailure = (error, id) =>
            {
                var problem = ServerErrors.Map(error, id.ToString()).Problem;
                return new(problem.Code, problem.Message, problem.CorrelationId, problem.SnapshotRequired);
            }
        });
        SetPublicHttp(startupInterfaces.Http);
    }
    public T Use<T>(Func<HostRuntime, T> operation) => Control.Use(operation);
    public Task<T> UseAsync<T>(Func<HostRuntime, Task<T>> operation) => Control.UseAsync(operation);
    public bool Busy() => Control.Busy();
    public ConfigurationSnapshot Configuration() => Control.Configuration();
    public void SaveConfiguration(HostConfiguration config) => Control.SaveConfiguration(config, null);
    public void SaveConfiguration(HostConfiguration config, string? expectedRevision) => Control.SaveConfiguration(config, expectedRevision);
    public void Mutate(ConfigurationMutation mutation) => Control.Mutate(mutation);
    public Task<ConfigurationSnapshot> ReloadAsync() => Control.ReloadAsync();
    public async ValueTask DisposeAsync() { SetPublicHttp(false); await Control.DisposeAsync(); }
    private void SetPublicHttp(bool enabled)
    {
        lock (sync)
        {
            if (enabled == (publicHttpLifetime is not null)) return;
            var previous = publicHttpLifetime;
            publicHttpLifetime = enabled ? new CancellationTokenSource() : null;
            previous?.Cancel(); previous?.Dispose();
        }
    }
}
