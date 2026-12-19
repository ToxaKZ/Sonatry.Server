using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Sonatry.Web.Server;

public sealed class WebConnectionState : CircuitHandler
{
    private volatile bool connected = true;
    public bool Connected => connected;
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken) { connected = true; return Task.CompletedTask; }
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken) { connected = false; return Task.CompletedTask; }
    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken) { connected = false; return Task.CompletedTask; }
}
