using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Sonatry.Configuration;
using Sonatry.Server;
using Sonatry.Web.Server;
using Xunit;

namespace Sonatry.Tests;

public sealed class WebIdentityTests
{
    [Fact]
    public void UnauthenticatedOrForeignIdentityCannotBorrowWebPrivileges()
    {
        using var directory = new TemporaryDirectory();
        var sessions = Sessions(directory, out _);
        Assert.Throws<ServerException>(() => WebAccess.Identity(new ClaimsPrincipal(), sessions));
        var claims = new[] { new Claim(ClaimTypes.Name, "other"), new Claim("sonatry:permission", "configure"),
            new Claim("sonatry:expires", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString()) };
        Assert.Throws<ServerException>(() => WebAccess.Identity(new ClaimsPrincipal(new ClaimsIdentity(claims, "OtherScheme")), sessions));
    }

    [Fact]
    public void ExpiredSessionFailsAndReadOnlySessionDoesNotBecomeOwner()
    {
        using var directory = new TemporaryDirectory();
        var sessions = Sessions(directory, out var credentials);
        var id = sessions.Create("Bearer " + credentials.Get("sonatry-host-read"), DateTimeOffset.UtcNow.AddHours(1))!;
        Assert.Throws<ServerException>(() => WebAccess.Identity(Principal(id, DateTimeOffset.UtcNow.AddHours(-1)), sessions));
        var actor = WebAccess.Identity(Principal(id, DateTimeOffset.UtcNow.AddHours(1)), sessions);
        Assert.Equal("mcp-read", actor.Name);
        Assert.Equal(new[] { "read" }, actor.Permissions);
        Assert.Throws<ServerException>(() => actor.Require("configure"));
    }

    [Fact]
    public void AmbiguousTokenCannotGrantTheFirstMatchingRole()
    {
        using var directory = new TemporaryDirectory();
        var sessions = Sessions(directory, out var credentials);
        var reader = credentials.Get("sonatry-host-read")!;
        credentials.Set("sonatry-host-owner", reader);

        Assert.Null(sessions.Create("Bearer " + reader, DateTimeOffset.UtcNow.AddHours(1)));
    }

    [Fact]
    public void ReassigningAKeyDoesNotTransferAnExistingWebSession()
    {
        using var directory = new TemporaryDirectory();
        var sessions = Sessions(directory, out var credentials);
        var reader = credentials.Get("sonatry-host-read")!;
        var id = sessions.Create("Bearer " + reader, DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal("mcp-read", sessions.Get(id)?.Name);

        credentials.Remove("sonatry-host-read");
        credentials.Set("sonatry-host-owner", reader);

        Assert.Null(sessions.Get(id));
    }

    [Theory]
    [InlineData("[null]")]
    [InlineData("""[{"Name":"reader","CredentialName":"read"}]""")]
    [InlineData("""[{"Name":"owner","CredentialName":"shared","Permissions":["configure"]},{"Name":"reader","CredentialName":"shared","Permissions":["read"]}]""")]
    [InlineData("""[{"Name":"user","CredentialName":"first","Permissions":["read"]},{"Name":"user","CredentialName":"second","Permissions":["configure"]}]""")]
    public void InvalidOrAmbiguousIdentitiesFailAtStartup(string definitions)
    {
        using var directory = new TemporaryDirectory();
        var options = ServerOptions.Parse(["--config", Path.Combine(directory.Path, "config.json")]);
        File.WriteAllText(options.AccessFile, definitions);

        Assert.Throws<ArgumentException>(() => new AccessTokenStore(options));
    }

    [Fact]
    public void RotationRemovalAndLogoutInvalidateExistingCookieAndCircuitIdentities()
    {
        using var directory = new TemporaryDirectory();
        var sessions = Sessions(directory, out var credentials);
        var expires = DateTimeOffset.UtcNow.AddHours(1);
        string Login() => sessions.Create("Bearer " + credentials.Get("sonatry-host-owner"), expires)!;
        var principal = Principal(Login(), expires);
        Assert.Contains("configure", WebAccess.Identity(principal, sessions).Permissions);
        credentials.Set("sonatry-host-owner", new string('x', 64));
        Assert.Throws<ServerException>(() => WebAccess.Identity(principal, sessions));
        principal = Principal(Login(), expires);
        credentials.Remove("sonatry-host-owner");
        Assert.Throws<ServerException>(() => WebAccess.Identity(principal, sessions));
        credentials.Set("sonatry-host-owner", new string('y', 64));
        var id = Login();
        principal = Principal(id, expires);
        sessions.Remove(id);
        Assert.Throws<ServerException>(() => WebAccess.Identity(principal, sessions));
    }

    private static WebSessionStore Sessions(TemporaryDirectory directory, out ICredentialStore credentials)
    {
        var config = Path.Combine(directory.Path, "config.json");
        var options = new ServerOptions(config, "http://127.0.0.1:19177", Path.Combine(directory.Path, "access.json"), false);
        var tokens = new AccessTokenStore(options);
        credentials = CredentialService.ForConfiguration(config).Store;
        return new(tokens);
    }

    private static ClaimsPrincipal Principal(string id, DateTimeOffset expires) => new(new ClaimsIdentity(
        [new Claim("sonatry:session", id), new Claim("sonatry:expires", expires.ToUnixTimeSeconds().ToString()),
         new Claim("sonatry:permission", "configure")], WebUiPlugin.Scheme));

    [Theory]
    [InlineData("/web", true)]
    [InlineData("/web/imports", true)]
    [InlineData("/_blazor/negotiate", true)]
    [InlineData("/_framework/blazor.web.js", true)]
    [InlineData("/web-fake", false)]
    [InlineData("/api/v1/config", false)]
    [InlineData("/client/v1/sessions", false)]
    [InlineData("/transfers/v1/imports", false)]
    public void OnlyWebPathsCanUseCookieInsteadOfBearer(string path, bool expected)
        => Assert.Equal(expected, WebUiPlugin.Owns(new PathString(path)));
}
