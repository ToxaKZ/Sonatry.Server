using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Sonatry.Configuration;
using Sonatry.Server;
using Sonatry.Web.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class WebSettingsApplyTests
{
    [Fact]
    public async Task ApplyRefreshesTheWorkspaceAfterSuccessfulReloadAndNeverAfterRejectedReload()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var sessions = new WebSessionStore(new AccessTokenStore(fixture.Workspace.Options));
        var credentials = CredentialService.ForConfiguration(fixture.Workspace.Options.ConfigurationPath).Store;
        var expires = DateTimeOffset.UtcNow.AddHours(1);
        var session = sessions.Create("Bearer " + credentials.Get("sonatry-host-owner"), expires)!;
        var authentication = new ServerAuthenticationStateProvider();
        authentication.SetAuthenticationState(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sonatry:session", session), new Claim("sonatry:expires", expires.ToUnixTimeSeconds().ToString())], WebUiPlugin.Scheme)))));
        var refreshes = 0;
        var applied = EventCallback.Factory.Create(this, () =>
        {
            Assert.Equal("applied-scope", fixture.Workspace.Use(runtime => runtime.Configuration.ScopeId));
            refreshes++;
        });
        var settings = new WebSettingsApplyProbe(fixture.Server, new(authentication, sessions), applied);
        await settings.InitializeAsync();
        fixture.Server.MutateConfiguration(fixture.Owner, new("setHost", Key: "scopeId", Value: "applied-scope"));

        await settings.ApplySettingsAsync();

        Assert.Null(settings.Failure);
        Assert.Equal(1, refreshes);
        fixture.Workspace.JobsBusy = () => true;
        await settings.ApplySettingsAsync();
        Assert.NotNull(settings.Failure);
        Assert.Equal(1, refreshes);
    }
}
