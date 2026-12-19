using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sonatry.Api;
using Sonatry.Client;

namespace Sonatry.Server.Verification;

public static class ServerVerification
{
    public static async Task RunAsync(string workspace)
    {
        await using var host = new VerificationHost(workspace);
        var assertions = new List<string>();
        void Check(bool condition, string name) { if (!condition) throw new InvalidOperationException("FAILED: " + name); assertions.Add(name); }
        await BoundaryChecks.RunAsync(host, Check);
        await host.StartAsync();
        using var owner = host.Owner; using var reader = host.Reader;
        using var bridgeOwner = new SonatryClient(host.Address, host.OwnerToken) { ClientInterface = "cli" };
        using var bridgeReader = new SonatryClient(host.Address, host.ReadToken) { ClientInterface = "tui" };
        var capabilities = await owner.GetCapabilitiesAsync();
        Check(!capabilities.McpControlEnabled, "MCP control is disabled by default");
        var emptyJobs = await reader.ListJobsAsync();
        Check(emptyJobs.Items.Count == 0 && emptyJobs.NextOffset is null, "read-only jobs listing reports an empty persisted queue");
        await ExpectAsync(async () => { await reader.ListJobsAsync(-1); }, 400, "invalid_request"); assertions.Add("jobs pagination rejects a negative offset");
        await ExpectAsync(async () => { await reader.ListJobsAsync(limit: 101); }, 400, "invalid_request"); assertions.Add("jobs pagination enforces its maximum page size");
        var capture = await reader.ListCaptureAsync();
        Check(capture.Count == 2 && capture.All(c => c.Devices.Count > 0 || !c.Available && c.UnavailableReason is not null), "HTTP capture discovery reports real devices or an explicit source blocker without recording");
        await ExpectAsync(async () => { await reader.RequestCapturePermissionAsync("macos-microphone"); }, 403, "forbidden"); assertions.Add("read scope rejects permission requests before contacting the audio source");
        await ExpectAsync(async () => { await owner.StartCaptureAsync(new([], "invalid-capture")); }, 400, "invalid_capture_selection"); assertions.Add("empty capture selection is rejected without recording");
        await using (var readMcp = await ConnectAsync(host, host.ReadToken))
        {
            var tools = await readMcp.ListToolsAsync();
            Check(tools.Count >= 9 && tools.All(t => t.ProtocolTool.Annotations?.ReadOnlyHint == true), "actual MCP HTTP client lists read tools only by default");
            var sameHost = await ReadToolAsync<HostCapabilities>(readMcp, "sonatry_capabilities");
            Check(sameHost.HostId == capabilities.HostId, "MCP and HTTP use the same host ID");
            var sameCapture = await ReadToolAsync<IReadOnlyList<AudioCaptureStatus>>(readMcp, "sonatry_capture");
            Check(sameCapture.Select(c => c.SourceId).SequenceEqual(capture.Select(c => c.SourceId)), "MCP discovers the same source modules as HTTP without permission requests");
        }
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using (var denied = await http.GetAsync(new Uri(host.Address, "api/v1/capabilities"))) Check(denied.StatusCode == HttpStatusCode.Unauthorized, "missing bearer returns 401");
        using (var crossOrigin = new HttpRequestMessage(HttpMethod.Get, new Uri(host.Address, "api/v1/capabilities")))
        {
            crossOrigin.Headers.Authorization = new("Bearer", host.OwnerToken); crossOrigin.Headers.Add("Origin", "https://example.com");
            using var result = await http.SendAsync(crossOrigin);
            Check(result.StatusCode == HttpStatusCode.Forbidden, "cross-origin browser requests are denied");
        }
        using (var specification = new HttpRequestMessage(HttpMethod.Get, new Uri(host.Address, "api/v1/openapi.json")))
        {
            specification.Headers.Authorization = new("Bearer", host.OwnerToken);
            using var result = await http.SendAsync(specification);
            var text = await result.Content.ReadAsStringAsync();
            await File.WriteAllTextAsync(Path.Combine(host.DirectoryPath, "openapi.json"), text);
            using var json = JsonDocument.Parse(text);
            Check(result.IsSuccessStatusCode && json.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString() == "bearer", "OpenAPI documents the authenticated HTTP API");
            var paths = json.RootElement.GetProperty("paths");
            Check(paths.TryGetProperty(ApiPaths.PublicPrefix + "/capabilities", out _) &&
                !paths.EnumerateObject().Any(path => path.Name.StartsWith(ApiPaths.ClientPrefix, StringComparison.Ordinal)),
                "OpenAPI lists public routes and excludes the client bridge");
        }
        await ExpectAsync(async () => { await reader.GetConfigurationAsync(); }, 403, "forbidden"); assertions.Add("read token cannot configure");
        await ExpectAsync(async () => { await owner.GetSessionAsync(Guid.NewGuid()); }, 404, "not_found"); assertions.Add("unknown session returns 404");
        var file = Path.Combine(workspace, ".local", "audio", "jfk.wav");
        var imported = await owner.ImportWavAsync(file);
        var repeated = await owner.ImportWavAsync(file);
        Check(imported.Id == repeated.Id, "identical managed imports are deduplicated for retry");
        await ExpectAsync(async () => { await reader.CreateSessionAsync(new(imported.Id, "denied")); }, 403, "forbidden"); assertions.Add("read token cannot create a session");
        await ExpectAsync(async () => { await owner.CreateSessionAsync(new(imported.Id, "bad-profile", "missing")); }, 400, "invalid_profile"); assertions.Add("invalid profile is rejected");
        await ExpectAsync(async () => { await owner.CreateSessionAsync(new(Guid.NewGuid(), "missing-import")); }, 404, "not_found"); assertions.Add("unknown managed import is rejected");
        using (var traversal = new HttpRequestMessage(HttpMethod.Post, new Uri(host.Address, "api/v1/sessions")))
        {
            traversal.Headers.Authorization = new("Bearer", host.OwnerToken);
            traversal.Content = JsonContent.Create(new { importId = "../../etc/passwd", idempotencyKey = "path" });
            using var result = await http.SendAsync(traversal);
            Check(result.StatusCode == HttpStatusCode.BadRequest, "remote filesystem path cannot replace managed import ID");
        }
        foreach (var prefix in new[] { ApiPaths.PublicPrefix, ApiPaths.ClientPrefix })
        {
            using var oversized = new HttpRequestMessage(HttpMethod.Put, new Uri(host.Address, prefix + "/credentials/fake"));
            oversized.Headers.Authorization = new("Bearer", host.OwnerToken);
            if (prefix == ApiPaths.ClientPrefix) oversized.Headers.Add(ApiPaths.ClientHeader, "cli");
            oversized.Content = new StringContent(new string('x', 40000));
            oversized.Content.Headers.ContentType = new("application/json");
            using var result = await http.SendAsync(oversized);
            Check(result.StatusCode == HttpStatusCode.RequestEntityTooLarge, $"{prefix} credential request limit returns 413");
        }
        var longImport = await bridgeOwner.ImportWavAsync(Path.Combine(workspace, ".local", "audio", "long.wav"));
        var first = await owner.CreateSessionAsync(new(longImport.Id, "two-a", Title: "cancel me"));
        var secondCommand = new CreateSessionCommand(imported.Id, "two-b", Title: "keep me", KeepAudio: true);
        var second = await owner.CreateSessionAsync(secondCommand);
        var again = await owner.CreateSessionAsync(secondCommand);
        Check(second.Id == again.Id, "duplicate create returns the same session ID");
        await ExpectAsync(async () => { await owner.CreateSessionAsync(secondCommand with { Title = "different" }); }, 409, "idempotency_conflict"); assertions.Add("conflicting duplicate create returns 409");
        await ExpectAsync(async () => { await owner.ReloadAsync(); }, 409, "host_busy"); assertions.Add("plugin reload is rejected while sessions process");
        await owner.CancelSessionAsync(first.Id, confirmed: true);
        Check((await owner.GetSessionAsync(first.Id)).State == SessionState.Canceled, "first real WAV session is canceled");
        var completed = await WaitAsync(owner, second.Id);
        Check(completed.State == SessionState.Completed && completed.SegmentCount > 0, "second real Whisper WAV session completes independently");
        var transcript = await reader.GetTranscriptAsync(second.Id, 0, 1);
        Check(transcript.Segments.Count == 1 && transcript.Segments[0].Text.Contains("fellow", StringComparison.OrdinalIgnoreCase), "real structured transcript is readable and paged");
        Check(transcript.Session.Tracks.All(t => t.Location == "managed-audio"), "host filesystem paths are not exposed in session tracks");
        var initial = new List<SessionEventMessage>();
        await foreach (var item in reader.WatchSessionAsync(second.Id)) initial.Add(item);
        Check(initial.Count > 2 && initial[0].Sequence == 1 && initial[^1].Sequence == completed.LastEventSequence, "real SSE returns the bounded session history");
        var resumed = new List<SessionEventMessage>();
        await foreach (var item in bridgeReader.WatchSessionAsync(second.Id, initial[0].Sequence!.Value)) resumed.Add(item);
        Check(resumed.Count == initial.Count - 1 && resumed[0].Sequence == 2, "SSE reconnect through the client bridge resumes after the exact sequence");
        await ExpectAsync(async () => { await foreach (var _ in reader.WatchSessionAsync(second.Id, long.MaxValue)) { } }, 409, "event_history_unavailable", snapshotRequired: true); assertions.Add("SSE invalid replay requests a fresh snapshot");
        Check((await owner.StopSessionAsync(second.Id)).State == SessionState.Completed, "stop endpoint is idempotent for a completed session");
        var disconnected = await owner.CreateSessionAsync(new(longImport.Id, "disconnect"));
        using (var subscription = new CancellationTokenSource())
        {
            await foreach (var _ in reader.WatchSessionAsync(disconnected.Id, cancellationToken: subscription.Token)) { subscription.Cancel(); break; }
        }
        Check((await WaitAsync(owner, disconnected.Id)).State == SessionState.Completed, "disconnecting SSE does not cancel the server-owned session");
        for (var retry = 0; retry < 100 && (await reader.SearchAsync("fellow")).Items.All(h => h.SessionId != second.Id); retry++) await Task.Delay(20);
        Check((await reader.SearchAsync("fellow")).Items.Any(h => h.SessionId == second.Id), "archive search finds the same real session");
        var panels = await reader.ListPanelsAsync();
        var meter = panels.First(p => p.Id.EndsWith(".meter", StringComparison.Ordinal));
        var panel = await reader.GetPanelAsync(meter.Id, sessionId: second.Id);
        Check(panel.Content is not null && panel.Error is null, "remote plugin meter panel carries common presentation data");
        await owner.SetCredentialAsync("verification-fake", "fake-token-for-local-tests-only");
        Check((await owner.ListCredentialsAsync()).Contains("verification-fake"), "credentials set/list returns names only");
        using (var getSecret = new HttpRequestMessage(HttpMethod.Get, new Uri(host.Address, "api/v1/credentials/verification-fake")))
        {
            getSecret.Headers.Authorization = new("Bearer", host.OwnerToken);
            using var result = await http.SendAsync(getSecret);
            Check(!result.IsSuccessStatusCode, "no get-secret endpoint exists");
        }
        await owner.RemoveCredentialAsync("verification-fake", confirmed: true);
        Check(!(await owner.ListCredentialsAsync()).Contains("verification-fake"), "credential removal works");
        var settings = await owner.GetConfigurationAsync();
        await owner.MutateConfigurationAsync(new("setHost", Key: "activeProfile", Value: "local-vad"));
        Check((await owner.GetConfigurationAsync()).PendingReload, "saved plugin/profile changes report pending reload");
        await owner.PutConfigurationAsync(settings.Configuration, (await owner.GetConfigurationAsync()).Revision!);
        var job = await owner.StartAnalysisAsync(new(second.Id, "analysis-disabled", []));
        for (var retry = 0; retry < 200 && (job = await reader.GetJobAsync(job.Id)).Status is "pending" or "running"; retry++) await Task.Delay(25);
        Check(job.Status == "failed" && job.Error?.Code == "remote_provider_disabled", "analysis has a real job ID and refuses disabled remote access before key resolution");
        var otherJob = await owner.StartAnalysisAsync(new(second.Id, "analysis-disabled-second", []));
        for (var retry = 0; retry < 200 && (otherJob = await reader.GetJobAsync(otherJob.Id)).Status is "pending" or "running"; retry++) await Task.Delay(25);
        var firstJobsPage = await reader.ListJobsAsync(limit: 1);
        var secondJobsPage = await reader.ListJobsAsync(firstJobsPage.NextOffset ?? throw new IOException("Missing jobs continuation."), 1);
        Check(firstJobsPage.Items.Count == 1 && firstJobsPage.NextOffset == 1 && secondJobsPage.Items.Count == 1 && secondJobsPage.NextOffset is null &&
            new[] { firstJobsPage.Items[0].Id, secondJobsPage.Items[0].Id }.ToHashSet().SetEquals(new[] { job.Id, otherJob.Id }), "HTTP jobs pages contain actual job IDs without overlap or a false continuation");
        Check(firstJobsPage.Items[0].CreatedAt >= secondJobsPage.Items[0].CreatedAt, "jobs list is ordered newest first");
        Check((await reader.ListJobsAsync(100)).Items.Count == 0 && (await reader.ListJobsAsync(100)).NextOffset is null, "jobs pagination beyond the persisted queue is empty");
        var tracks = await reader.GetAudioTracksAsync(second.Id);
        Check(tracks.Count == 1, "retained WAV is available by managed track ID");
        var download = Path.Combine(host.DirectoryPath, "download.wav");
        await bridgeReader.DownloadAudioAsync(second.Id, tracks[0].TrackId, download);
        Check(EmbeddedNativeChecks.ReadPcm(download).AsSpan().SequenceEqual(EmbeddedNativeChecks.ReadPcm(file)),
            "retained audio download through the client bridge preserves every PCM sample");
        var reloaded = await owner.ReloadAsync();
        Check(!reloaded.PendingReload, "idle plugin reload reuses server identity and restores archive");
        Check((await owner.GetCapabilitiesAsync()).HostId == capabilities.HostId, "configuration reload retains HTTP host identity");
        await host.StopAsync(); await host.StartAsync(control: true);
        using var newOwner = host.Owner;
        Check((await newOwner.GetJobAsync(job.Id)).Status == "failed", "analysis job state survives host restart");
        Check((await newOwner.CreateSessionAsync(secondCommand)).Id == second.Id, "idempotent creation survives host restart without a duplicate session");
        await using (var mcp = await ConnectAsync(host, host.ReadToken))
        {
            var tools = await mcp.ListToolsAsync();
            Check(tools.Any(t => t.Name == "sonatry_create_session"), "explicit server control flag exposes mutation tools");
            var denied = await mcp.CallToolAsync("sonatry_cancel_session", new Dictionary<string, object?> { ["sessionId"] = second.Id });
            Check(denied.IsError == true && Text(denied).Contains("forbidden", StringComparison.Ordinal), "actual MCP read token cannot bypass the shared control permission");
            var remote = await ReadToolAsync<TranscriptPage>(mcp, "sonatry_transcript", new() { ["sessionId"] = second.Id, ["limit"] = 1 });
            Check(remote.Session.Id == second.Id && remote.Segments[0].SegmentId == transcript.Segments[0].SegmentId, "actual MCP transcript has the same HTTP session and segment IDs");
            var search = await ReadToolAsync<CollectionPage<SearchHit>>(mcp, "sonatry_search", new() { ["query"] = "fellow", ["limit"] = 1 });
            Check(search.Items.Count == 1, "actual MCP search supports bounded pagination");
            var status = await ReadToolAsync<JobSnapshot>(mcp, "sonatry_job", new() { ["jobId"] = job.Id });
            Check(status.Id == job.Id && status.Status == "failed", "actual MCP reads the persisted job status");
            var listed = await ReadToolAsync<CollectionPage<JobSnapshot>>(mcp, "sonatry_jobs", new() { ["limit"] = 1 });
            Check(listed.Items.Count == 1 && listed.Items[0].Id == firstJobsPage.Items[0].Id && listed.NextOffset == 1, "read-only MCP jobs listing sees the same persisted HTTP IDs and continuation after restart");
            var badJobsPage = await mcp.CallToolAsync("sonatry_jobs", new Dictionary<string, object?> { ["limit"] = 101 });
            Check(badJobsPage.IsError == true && Text(badJobsPage).Contains("invalid_request", StringComparison.Ordinal), "MCP jobs uses the same pagination validation as HTTP");
        }
        var bridge = Path.Combine(AppContext.BaseDirectory, "Sonatry.Mcp.dll");
        await using (var stdio = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet", Arguments = [bridge, "--server", host.Address.ToString(), "--config", host.ConfigurationPath], Name = "Sonatry stdio verification"
        })))
        {
            var tools = await stdio.ListToolsAsync();
            var same = await ReadToolAsync<HostCapabilities>(stdio, "sonatry_capabilities");
            Check(tools.Count > 0 && same.HostId == (await newOwner.GetCapabilitiesAsync()).HostId, "official MCP stdio client forwards to the existing HTTP host without another Core");
        }
        await using (var mcpOwner = await ConnectAsync(host, host.OwnerToken))
        {
            var created = await ReadToolAsync<SessionSnapshot>(mcpOwner, "sonatry_create_session", new() { ["importId"] = longImport.Id, ["idempotencyKey"] = "mcp-owner" });
            await mcpOwner.CallToolAsync("sonatry_cancel_session", new Dictionary<string, object?> { ["sessionId"] = created.Id, ["confirmed"] = true });
            Check((await newOwner.GetSessionAsync(created.Id)).State == SessionState.Canceled, "explicitly authorized MCP control creates and cancels the HTTP-visible session");
            await SyntheticCaptureChecks.RunAsync(host, mcpOwner, Check);
        }
        await host.StopAsync();
        await InterfaceChecks.RunAsync(host, second.Id, Check);
        var report = Path.Combine(host.DirectoryPath, "report.json");
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(new { passed = assertions.Count, assertions }, ApiJson.Options));
        Console.WriteLine($"Passed {assertions.Count} HTTP/MCP assertions. Report: {report}");
    }
    private static async Task<SessionSnapshot> WaitAsync(SonatryClient client, Guid id)
    {
        for (var i = 0; i < 1200; i++)
        {
            var session = await client.GetSessionAsync(id);
            if (session.State is SessionState.Completed or SessionState.Canceled or SessionState.Failed or SessionState.Interrupted) return session;
            await Task.Delay(50);
        }
        throw new TimeoutException("Session did not finish within sixty seconds.");
    }
    private static async Task ExpectAsync(Func<Task> action, int status, string code, bool snapshotRequired = false)
    {
        try { await action(); }
        catch (SonatryClientException error) when (error.StatusCode == status && error.Problem.Code == code && (!snapshotRequired || error.Problem.SnapshotRequired)) { return; }
        throw new InvalidOperationException($"Expected HTTP {status}/{code}.");
    }
    internal static Task<McpClient> ConnectAsync(VerificationHost host, string token) => McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
    { Endpoint = new Uri(host.Address, "mcp"), AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + token } }));
    internal static async Task<T> ReadToolAsync<T>(McpClient client, string name, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(name, arguments);
        if (result.IsError == true) throw new IOException("MCP tool failed: " + Text(result));
        return JsonSerializer.Deserialize<T>(Text(result), ApiJson.Options) ?? throw new IOException("MCP result was empty.");
    }
    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
}
