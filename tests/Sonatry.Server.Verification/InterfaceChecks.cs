using System.Net;
using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Configuration;

namespace Sonatry.Server.Verification;

public static class InterfaceChecks
{
    public static async Task RunAsync(VerificationHost host, Guid meetingId, Action<bool, string> check)
    {
        var defaults = new InterfaceSettings();
        var configuration = ConfigurationStore.Load(host.ConfigurationPath);
        ConfigurationStore.Save(host.ConfigurationPath, configuration with { Interfaces = defaults });
        await host.StartAsync(control: true);
        using var http = new HttpClient();
        using var owner = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "cli" };
        using var tui = new SonatryClient(host.Address, host.ReadToken) { ClientInterface = "tui" };
        using var tuiOwner = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "tui" };
        using var publicOwner = host.Owner;
        var hostId = (await owner.GetCapabilitiesAsync()).HostId;
        check((await owner.GetCapabilitiesAsync()).Interfaces == defaults && (await tui.GetCapabilitiesAsync()).Interfaces == defaults,
            "TUI and CLI connect through the client bridge with public HTTP disabled");
        check(await StatusAsync(http, host, ApiPaths.PublicPrefix + "/capabilities") == HttpStatusCode.NotFound &&
              await StatusAsync(http, host, ApiPaths.PublicPrefix + "/openapi.json") == HttpStatusCode.NotFound,
            "default interface profile leaves public HTTP and OpenAPI disabled");
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe) == HttpStatusCode.BadRequest &&
              await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe, "http") == HttpStatusCode.BadRequest,
            "client bridge probe requires a valid client header");
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe, "cli") == HttpStatusCode.NoContent,
            "enabled client probe returns 204");
        check(await StatusAsync(http, host, "mcp") == HttpStatusCode.NotFound,
            "explicitly disabled MCP stays unavailable with the legacy server control flag");
        var enabledHttp = await tuiOwner.MutateConfigurationAsync(new("enableInterface", Key: "http", Enabled: true));
        check(enabledHttp.Configuration.Interfaces?.Http == true && enabledHttp.ActiveInterfaces?.Http == true,
            "TUI interface mutation saves and activates HTTP immediately");
        check((await publicOwner.GetCapabilitiesAsync()).HostId == hostId &&
              await StatusAsync(http, host, ApiPaths.PublicPrefix + "/openapi.json") == HttpStatusCode.OK,
            "public HTTP and OpenAPI become available on the same running host");
        var disabledHttp = await tuiOwner.MutateConfigurationAsync(new("enableInterface", Key: "http", Enabled: false));
        check(disabledHttp.Configuration.Interfaces == defaults && disabledHttp.ActiveInterfaces == defaults,
            "disabling HTTP updates both saved and active settings");
        check(await StatusAsync(http, host, "/API/V1/capabilities", "cli") == HttpStatusCode.NotFound &&
              await StatusAsync(http, host, ApiPaths.PublicPrefix + "/openapi.json") == HttpStatusCode.NotFound,
            "disabling HTTP hides both public routes and OpenAPI, including alternate route casing");
        check((await owner.GetCapabilitiesAsync()).HostId == hostId && (await tui.GetCapabilitiesAsync()).HostId == hostId,
            "the existing CLI and TUI clients stay connected after HTTP is disabled");
        var replaced = disabledHttp.Configuration with { Interfaces = defaults with { Http = true } };
        check((await owner.PutConfigurationAsync(replaced, disabledHttp.Revision!)).ActiveInterfaces?.Http == true &&
              (await publicOwner.GetCapabilitiesAsync()).HostId == hostId,
            "replacing persisted configuration also applies the HTTP switch to the same host");
        await owner.MutateConfigurationAsync(new("enableInterface", Key: "http", Enabled: false));

        await owner.MutateConfigurationAsync(new("enableInterface", Key: "tui", Enabled: false));
        await owner.MutateConfigurationAsync(new("enableInterface", Key: "mcp", Enabled: true));
        var reloaded = await owner.ReloadAsync();
        var cliAndMcp = new InterfaceSettings(Tui: false, Mcp: true);
        check(reloaded.Configuration.Interfaces == cliAndMcp && reloaded.ActiveInterfaces == defaults,
            "processing reload preserves active interfaces until the server restarts");
        await host.StopAsync();
        await host.StartAsync();
        using var cliOwner = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "cli" };
        check((await cliOwner.GetCapabilitiesAsync()).Interfaces == cliAndMcp, "CLI and MCP profile takes effect on restart");
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe, "tui") == HttpStatusCode.Forbidden &&
              await StatusAsync(http, host, ApiPaths.PublicPrefix + "/capabilities", "tui") == HttpStatusCode.Forbidden,
            "server rejects the disabled TUI probe and legacy requests");
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + "/capabilities", "cli") == HttpStatusCode.OK,
            "server allows the enabled CLI surface");
        await cliOwner.MutateConfigurationAsync(new("enableInterface", Key: "cli", Enabled: false));
        await host.StopAsync();
        await host.StartAsync();
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + "/capabilities") == HttpStatusCode.NotFound &&
              await StatusAsync(http, host, ApiPaths.PublicPrefix + "/capabilities") == HttpStatusCode.NotFound,
            "MCP-only profile removes the client HTTP bridge");
        await using var mcp = await ServerVerification.ConnectAsync(host, host.ReadToken);
        var capabilities = await ServerVerification.ReadToolAsync<HostCapabilities>(mcp, "sonatry_capabilities");
        check(capabilities.Interfaces == new InterfaceSettings(Tui: false, Cli: false, Mcp: true),
            "actual MCP client reads MCP-only host capabilities");
        await host.StopAsync();

        var httpOnly = new InterfaceSettings(Tui: false, Cli: false, Http: true);
        configuration = ConfigurationStore.Load(host.ConfigurationPath);
        ConfigurationStore.Save(host.ConfigurationPath, configuration with { Interfaces = httpOnly });
        await host.StartAsync();
        using var httpOwner = host.Owner;
        using var httpReader = host.Reader;
        check((await httpOwner.GetCapabilitiesAsync()).Interfaces == httpOnly,
            "HTTP-only profile exposes the public API");
        const string updatedNotes = "Saved through the HTTP-only host.";
        await httpOwner.SetNotesAsync(meetingId, updatedNotes, (await httpOwner.GetNotesSnapshotAsync(meetingId)).Revision);
        check(await httpReader.GetNotesAsync(meetingId) == updatedNotes,
            "HTTP-only profile updates and reads the previously archived meeting");
        check(await StatusAsync(http, host, ApiPaths.PublicPrefix + "/openapi.json") == HttpStatusCode.OK &&
              await StatusAsync(http, host, "mcp") == HttpStatusCode.NotFound,
            "HTTP-only profile exposes OpenAPI with MCP disabled");
        check(await StatusAsync(http, host, ApiPaths.ClientPrefix + "/capabilities") == HttpStatusCode.NotFound &&
              await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe, "cli") == HttpStatusCode.Forbidden &&
              await StatusAsync(http, host, ApiPaths.ClientPrefix + ApiPaths.ClientProbe, "tui") == HttpStatusCode.Forbidden,
            "HTTP-only profile keeps both clients disabled");
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, VerificationHost host, string path, string? surface = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(host.Address, path));
        request.Headers.Authorization = new("Bearer", host.OwnerToken);
        if (surface is not null) request.Headers.Add(ApiPaths.ClientHeader, surface);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
