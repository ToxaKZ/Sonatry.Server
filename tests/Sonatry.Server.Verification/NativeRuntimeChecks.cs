using System.Text.Json;
using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Composition;
using Sonatry.Configuration;

namespace Sonatry.Server.Verification;

public static class NativeRuntimeChecks
{
    public static async Task RunAsync(string workspace)
    {
        await using var host = new VerificationHost(workspace);
        var assertions = new List<string>();
        void Check(bool condition, string name)
        { if (!condition) throw new InvalidOperationException("FAILED: " + name); assertions.Add(name); }
        await EmbeddedNativeChecks.RunAsync(workspace, host.DirectoryPath, Check);
        var config = ConfigurationStore.Load(host.ConfigurationPath);
        foreach (var id in new[] { "metered-wav", "energy-vad", "macos-microphone", "macos-system" })
            config.Plugins[id] = config.Plugins[id] with { Enabled = false };
        config = config with { FileSourceId = "wav", Interfaces = new(Mcp: true, Http: true, Web: true) };
        var stats = Environment.GetEnvironmentVariable("SONATRY_STATS_PLUGIN");
        if (!string.IsNullOrEmpty(stats))
        {
            var folder = Path.Combine(host.DirectoryPath, "plugins", "stats");
            Directory.CreateDirectory(folder);
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(stats)!))
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            config.Plugins["stats"] = new("transcript-stats", true, new() { ["minimumWords"] = "1" });
        }
        ConfigurationStore.Save(host.ConfigurationPath, config);
        await host.StartAsync();
        using var owner = host.Owner;
        using var reader = host.Reader;
        using var cli = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "cli" };
        using var tui = new SonatryClient(host.Address, host.ReadToken) { ClientInterface = "tui" };
        var capabilities = await owner.GetCapabilitiesAsync();
        Check((await cli.GetCapabilitiesAsync()).HostId == capabilities.HostId && (await tui.GetCapabilitiesAsync()).HostId == capabilities.HostId,
            "HTTP, CLI and TUI share one native-backed host");
        using (var web = new HttpClient())
        {
            using var response = await web.GetAsync(new Uri(host.Address, "/"));
            Check(response.IsSuccessStatusCode && (await response.Content.ReadAsStringAsync()).Contains("Sonatry", StringComparison.OrdinalIgnoreCase),
                "Web plugin serves its authenticated workspace entry");
        }
        await using (var mcp = await ServerVerification.ConnectAsync(host, host.ReadToken))
        {
            var same = await ServerVerification.ReadToolAsync<HostCapabilities>(mcp, "sonatry_capabilities");
            Check(same.HostId == capabilities.HostId, "official MCP SDK connects to the same native-backed host");
        }
        var import = await owner.ImportWavAsync(Path.Combine(workspace, ".local", "audio", "jfk.wav"));
        var first = await owner.CreateSessionAsync(new(import.Id, "native-first", Title: "Native persisted WAV", KeepAudio: true));
        var second = await owner.CreateSessionAsync(new(import.Id, "native-canceled", Title: "Canceled independently"));
        await owner.CancelSessionAsync(second.Id, confirmed: true);
        Check((await owner.GetSessionAsync(second.Id)).State == SessionState.Canceled, "second server session cancels independently");
        var terminal = await WaitAsync(owner, first.Id);
        Check(terminal.State == SessionState.Completed, "server finishes real native Whisper");
        var transcript = await reader.GetTranscriptAsync(first.Id);
        Check(transcript.Segments.Count > 0 && transcript.Segments.Any(segment => segment.Text.Contains("country", StringComparison.OrdinalIgnoreCase)),
            "structured HTTP transcript contains actual recognized speech");
        Check((await tui.GetTranscriptAsync(first.Id)).Segments.Select(segment => segment.SegmentId)
            .SequenceEqual(transcript.Segments.Select(segment => segment.SegmentId)), "TUI client reads the same segment IDs");
        var eventCount = 0;
        await foreach (var _ in cli.WatchSessionAsync(first.Id)) eventCount++;
        Check(eventCount > 2, "CLI client receives native session events through SSE");
        for (var retry = 0; retry < 100 && (await reader.SearchAsync("country")).Items.All(hit => hit.SessionId != first.Id); retry++) await Task.Delay(20);
        Check((await reader.SearchAsync("country")).Items.Any(hit => hit.SessionId == first.Id), "native Data FTS finds the server meeting");
        await owner.SetNotesAsync(first.Id, "Reviewed native meeting", 0);
        Check(await reader.GetNotesAsync(first.Id) == "Reviewed native meeting", "versioned native Notes writes round-trip through HTTP");
        var operations = await owner.ListOperationsAsync();
        Check(operations.Count > 10 && (await cli.ListOperationsAsync()).Select(operation => operation.Id).SequenceEqual(operations.Select(operation => operation.Id)),
            "HTTP and CLI expose the same operation catalog");
        if (!string.IsNullOrEmpty(stats))
        {
            var definition = operations.Single(operation => operation.Id == "plugin.stats.statistics");
            var output = await reader.InvokeOperationAsync(definition.Id, new(JsonSerializer.SerializeToElement(new { sessionId = first.Id })));
            Check(output.GetProperty("segmentCount").GetInt32() > 0, "external DLL adds a working shared operation without server rebuild");
            Check((await tui.ListPanelsAsync()).Any(panel => panel.Id.StartsWith("stats", StringComparison.Ordinal)), "external DLL adds TUI/common panels");
        }
        await host.StopAsync();
        await host.StartAsync();
        using (var reopened = host.Reader)
        {
            Check((await reopened.GetTranscriptAsync(first.Id)).Segments.Count == transcript.Segments.Count,
                "server restart reopens the native archive without losing segments");
            Check(await reopened.GetNotesAsync(first.Id) == "Reviewed native meeting", "server restart preserves Notes");
        }
        await host.StopAsync();
        await InterfaceChecks.RunAsync(host, first.Id, Check);
        var report = Path.Combine(host.DirectoryPath, "native-report.json");
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { passed = assertions.Count, assertions }, ApiJson.Options));
        Console.WriteLine($"Passed {assertions.Count} native server assertions. Report: {report}");
    }
    private static async Task<SessionSnapshot> WaitAsync(SonatryClient client, Guid id)
    {
        for (var attempt = 0; attempt < 3600; attempt++)
        {
            var snapshot = await client.GetSessionAsync(id);
            if (snapshot.State is SessionState.Completed or SessionState.Canceled or SessionState.Failed) return snapshot;
            await Task.Delay(50);
        }
        throw new TimeoutException("Native speech recognition exceeded three minutes.");
    }
}
