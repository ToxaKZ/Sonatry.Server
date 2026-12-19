using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sonatry.Api;
using Sonatry.Client;

namespace Sonatry.Server.Verification;

// Exercises MCP recording commands through the real source adapter without opening audio devices.
public static class SyntheticCaptureChecks
{
    public static async Task RunAsync(VerificationHost host, McpClient mcp, Action<bool, string> check)
    {
        if (!OperatingSystem.IsMacOSVersionAtLeast(14, 2)) return;
        using var owner = host.Owner;
        using var bridge = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "cli" };
        var saved = (await owner.GetConfigurationAsync()).Configuration;
        var helper = Path.Combine(host.DirectoryPath, "synthetic-capture");
        var samples = Convert.ToBase64String(new byte[1600 * sizeof(float)]);
        var permission = "{\"devices\":[{\"id\":\"synthetic-only\",\"name\":\"Synthetic test source\",\"isDefault\":true}],\"permission\":{\"state\":\"granted\",\"canRequest\":false,\"message\":\"Synthetic test: no OS permission requested\"}}";
        await File.WriteAllTextAsync(helper, $$"""
            #!/bin/sh
            case "$1" in
              devices|permission) printf '%s\n' '{{permission}}'; exit 0;;
              capture) ;;
              *) exit 2;;
            esac
            printf '%s\n' '{"type":"ready","sampleRate":16000,"channels":1}'
            printf '%s\n' '{"type":"frame","trackId":"mic","sequence":0,"positionSamples":0,"samples":"{{samples}}"}'
            printf '%s\n' '{"type":"frame","trackId":"system","sequence":0,"positionSamples":0,"samples":"{{samples}}"}'
            IFS= read -r command
            test "$command" = stop || exit 2
            printf '%s\n' '{"type":"frame","trackId":"mic","sequence":1,"positionSamples":1600,"samples":"{{samples}}"}'
            printf '%s\n' '{"type":"frame","trackId":"system","sequence":1,"positionSamples":1600,"samples":"{{samples}}"}'
            """);
        File.SetUnixFileMode(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await owner.MutateConfigurationAsync(new("setPlugin", "macos-microphone", "helperPath", helper));
        await owner.MutateConfigurationAsync(new("setPlugin", "macos-system", "helperPath", helper));
        await owner.ReloadAsync();
        Guid? captureId = null;
        try
        {
            var sources = await CallAsync<AudioCaptureStatus[]>("sonatry_capture");
            check(sources.Length == 2 && sources.All(s => s.Devices.Single().Id == "synthetic-only"), "MCP recording command test uses explicitly synthetic devices without touching hardware");
            var permissionResult = await CallAsync<AudioCapturePermission>("sonatry_request_capture_permission", new() { ["sourceId"] = "macos-microphone" });
            check(permissionResult.State == "granted", "MCP permission command reaches the source module (synthetic helper; no OS dialog)");
            var arguments = new Dictionary<string, object?>
            {
                ["selections"] = new AudioCaptureSelection[] { new("macos-microphone", "synthetic-only", "mic"), new("macos-system", "synthetic-only", "system") },
                ["idempotencyKey"] = "synthetic-mcp-capture", ["profileId"] = "capture", ["title"] = "Synthetic MCP recording contract test"
            };
            var started = await CallAsync<SessionSnapshot>("sonatry_start_capture", arguments);
            captureId = started.Id;
            var repeated = await CallAsync<SessionSnapshot>("sonatry_start_capture", arguments);
            check(started.Id == repeated.Id && started.Tracks.Count == 2, "MCP can start two selected tracks and retry without a duplicate recording (synthetic helper)");
            for (var attempt = 0; attempt < 500 && started.State == SessionState.Starting; attempt++)
            { await Task.Delay(10); started = await owner.GetSessionAsync(started.Id); }
            check(started.State == SessionState.Running, "synthetic source preparation reaches Running before testing graceful stop");

            using var http = new HttpClient();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var eventsPath = $"/sessions/{started.Id}/events";
            using var publicStream = await OpenEventsAsync(ApiPaths.PublicPrefix);
            using var bridgeStream = await OpenEventsAsync(ApiPaths.ClientPrefix, "cli");
            var publicEvents = publicStream.Content.ReadAsStringAsync(deadline.Token);
            var bridgeEvents = bridgeStream.Content.ReadAsStringAsync(deadline.Token);
            await bridge.MutateConfigurationAsync(new("enableInterface", Key: "http", Enabled: false), deadline.Token);
            await publicEvents;
            check(!bridgeEvents.IsCompleted && (await bridge.GetSessionAsync(started.Id)).State == SessionState.Running,
                "disabling public HTTP closes public SSE while the client event stream and recording stay active");

            var stopped = await CallAsync<SessionSnapshot>("sonatry_stop_session", new() { ["sessionId"] = started.Id });
            check(stopped.State == SessionState.Completed && stopped.Failure is null, "MCP graceful stop drains the synthetic native-source process and completes both tracks");
            check((await bridgeEvents).Contains("\"state\":\"completed\"", StringComparison.Ordinal),
                "the same client event stream receives session completion with public HTTP disabled");
            await bridge.MutateConfigurationAsync(new("enableInterface", Key: "http", Enabled: true), deadline.Token);
            var persisted = await owner.GetTranscriptAsync(started.Id);
            check(persisted.Session.State == SessionState.Completed && persisted.Session.Tracks.Count == 2, "HTTP reads the same completed MCP capture session after final archive persistence");

            async Task<HttpResponseMessage> OpenEventsAsync(string prefix, string? surface = null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(host.Address, prefix + eventsPath));
                request.Headers.Authorization = new("Bearer", host.ReadToken);
                if (surface is not null) request.Headers.Add(ApiPaths.ClientHeader, surface);
                var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                response.EnsureSuccessStatusCode();
                return response;
            }
        }
        finally
        {
            if (captureId.HasValue) await bridge.CancelSessionAsync(captureId.Value, confirmed: true);
            await bridge.PutConfigurationAsync(saved, (await bridge.GetConfigurationAsync()).Revision!, reload: true);
        }

        async Task<T> CallAsync<T>(string name, Dictionary<string, object?>? arguments = null)
        {
            var result = await mcp.CallToolAsync(name, arguments);
            var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
            if (result.IsError == true) throw new IOException("Synthetic capture MCP test failed: " + text);
            return JsonSerializer.Deserialize<T>(text, ApiJson.Options) ?? throw new IOException("Empty MCP result.");
        }
    }
}
