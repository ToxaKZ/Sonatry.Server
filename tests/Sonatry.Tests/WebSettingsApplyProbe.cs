using Microsoft.AspNetCore.Components;
using Sonatry.Server;
using Sonatry.Web.Server;

namespace Sonatry.Tests;

internal sealed class WebSettingsApplyProbe : WebSettingsBase
{
    public WebSettingsApplyProbe(ServerOperations operations, WebAccess access, EventCallback applied)
    {
        Operations = operations;
        Access = access;
        Applied = applied;
    }

    public Task InitializeAsync() => OnInitializedAsync();
    public Task ApplySettingsAsync() => ApplyAsync();
    public string? Failure => Error;
}
