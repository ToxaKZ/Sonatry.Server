using System.Text.Json;
using Sonatry.Client;
using Sonatry.Net.Host;
using Sonatry.Presentation;

namespace Sonatry.Cli;

internal static class PanelCommands
{
    public const string Usage = "panels list|show ID|invoke ID ACTION [--session ID --screen NAME --confirm --input FILE.json]";

    public static Task<object> RunAsync(string[] args, SonatryClient client) => RunAsync(args, client, null);
    public static Task<object> RunAsync(string[] args, HostRuntime runtime) => RunAsync(args, null, runtime);

    private static async Task<object> RunAsync(string[] args, SonatryClient? client, HostRuntime? runtime)
    {
        var count = args switch
        {
            ["panels", "list", ..] => 2,
            ["panels", "show", _, ..] => 3,
            ["panels", "invoke", _, _, ..] => 4,
            _ => throw new ArgumentException(Usage)
        };
        var invoke = args[1] == "invoke";
        var options = CliOptions.Read(args, count, invoke ? ["--screen", "--session", "--input"] : ["--screen", "--session"],
            invoke ? ["--confirm"] : []);
        var screen = options.GetValueOrDefault("--screen", "session");
        Guid? sessionId = options.TryGetValue("--session", out var session) ? Guid.Parse(session) : null;
        if (string.IsNullOrWhiteSpace(screen) || screen.Length > 64) throw new ArgumentException("Invalid panel screen.");
        if (args[1] == "list") return client is null ? runtime!.Panels.List(screen) : await client.ListPanelsAsync(screen);

        var input = options.TryGetValue("--input", out var path)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(path))
            : new Dictionary<string, string>();
        if (input is null || input.Count > 16 || input.Values.Any(value => value is null || value.Length > 10000))
            throw new ArgumentException("Panel action input exceeds limits.");

        var panelId = args[2];
        var confirmed = options.ContainsKey("--confirm");
        if (client is not null)
        {
            if (!invoke) return await client.GetPanelAsync(panelId, screen, sessionId);
            return await client.InvokePanelActionAsync(panelId, new(screen, sessionId, args[3], input, confirmed));
        }

        var context = new PanelContext(screen, sessionId, Session: sessionId is Guid id ? runtime!.Sessions.GetTranscript(id).Session : null);
        if (!invoke) return await runtime!.Panels.ReadAsync(panelId, context);
        await runtime!.Panels.InvokeAsync(panelId, context, args[3], input, confirmed);
        return new { invoked = args[3] };
    }
}
