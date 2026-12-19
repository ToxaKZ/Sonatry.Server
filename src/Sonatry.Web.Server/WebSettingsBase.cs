using Microsoft.AspNetCore.Components;
using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Server;

namespace Sonatry.Web.Server;

public abstract class WebSettingsBase : ComponentBase
{
    [Parameter] public EventCallback Applied { get; set; }
    [Inject] protected ServerOperations Operations { get; set; } = default!;
    [Inject] protected WebAccess Access { get; set; } = default!;
    protected ConfigurationSnapshot? Snapshot { get; private set; }
    protected string? Error { get; private set; }
    protected string? Notice { get; set; }
    protected bool Busy { get; private set; }

    protected override Task OnInitializedAsync() => RunAsync(actor => { Snapshot = Operations.Configuration(actor); return Task.CompletedTask; });

    protected async Task RunAsync(Func<AccessIdentity, Task> action)
    {
        Busy = true; Error = null; Notice = null;
        try
        {
            var actor = await Access.ActorAsync();
            actor.Require("configure");
            await action(actor);
            Snapshot = Operations.Configuration(actor);
        }
        catch (Exception exception) { Error = WebAccess.Error(exception); }
        finally { Busy = false; }
    }

    protected Task SaveAsync(HostConfiguration configuration) => RunAsync(async actor =>
    {
        await Operations.PutConfiguration(actor, new(configuration) { ExpectedRevision = Snapshot?.Revision });
        Notice = "Настройки сохранены. Примените их после завершения активных записей и заданий.";
    });

    protected Task ApplyAsync() => RunAsync(async actor =>
    {
        await Operations.Reload(actor);
        await Applied.InvokeAsync();
        Notice = "Настройки применены.";
    });
}
