using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Presentation;

namespace Sonatry.Client;

public sealed class SonatryClient : IDisposable
{
    private readonly HttpClient http;
    private readonly Uri server;
    private readonly string token;
    private readonly bool ownsClient;
    private volatile string? clientPrefix;
    public string? ClientInterface { get; init; }

    public SonatryClient(Uri server, string bearerToken)
        : this(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan }, server, bearerToken)
        => ownsClient = true;

    public SonatryClient(HttpClient http, Uri server, string bearerToken)
    {
        if (!server.IsAbsoluteUri || server.Scheme is not ("http" or "https") || !server.IsLoopback && server.Scheme != "https" ||
            server.UserInfo.Length > 0 || server.Query.Length > 0 || server.Fragment.Length > 0)
            throw new ArgumentException("Use a loopback HTTP URL or a trusted HTTPS Sonatry URL.", nameof(server));
        this.http = http;
        this.server = new Uri(server.AbsoluteUri.TrimEnd('/') + "/");
        token = bearerToken;
    }

    public async Task<HostCapabilities> GetCapabilitiesAsync(CancellationToken token = default)
    {
        var capabilities = await Get<HostCapabilities>("capabilities", token);
        if (capabilities.HostId == Guid.Empty || capabilities.Modules is null || capabilities.Profiles is null)
            throw new IOException("The selected address did not return Sonatry host capabilities. Check the server URL and port.");
        return capabilities;
    }
    public Task<IReadOnlyList<SessionSnapshot>> ListSessionsAsync(CancellationToken token = default) => Get<IReadOnlyList<SessionSnapshot>>("sessions", token);
    public Task<SessionSnapshot> GetSessionAsync(Guid id, CancellationToken token = default) => Get<SessionSnapshot>($"sessions/{id}", token);
    public Task<SessionSnapshot> CancelSessionAsync(Guid id, CancellationToken token = default, bool confirmed = false)
        => Send<SessionSnapshot>(HttpMethod.Post, $"sessions/{id}/cancel?confirmed={confirmed.ToString().ToLowerInvariant()}", null, token);
    public Task<SessionSnapshot> CreateSessionAsync(CreateSessionCommand command, CancellationToken token = default) => Send<SessionSnapshot>(HttpMethod.Post, "sessions", command, token);
    public Task<SessionSnapshot> StopSessionAsync(Guid id, CancellationToken token = default) => Send<SessionSnapshot>(HttpMethod.Post, $"sessions/{id}/stop", null, token, TimeSpan.FromMinutes(5));
    public Task<IReadOnlyList<AudioCaptureStatus>> ListCaptureAsync(CancellationToken token = default) => Get<IReadOnlyList<AudioCaptureStatus>>("capture", token);
    public Task<AudioCapturePermission> RequestCapturePermissionAsync(string sourceId, CancellationToken token = default) => Send<AudioCapturePermission>(HttpMethod.Post, $"capture/{Uri.EscapeDataString(sourceId)}/permission", null, token, TimeSpan.FromMinutes(5));
    public Task<SessionSnapshot> StartCaptureAsync(CreateCaptureCommand command, CancellationToken token = default) => Send<SessionSnapshot>(HttpMethod.Post, "capture/sessions", command, token);
    public Task<TranscriptPage> GetTranscriptAsync(Guid id, int offset = 0, int limit = 50, CancellationToken token = default) => Get<TranscriptPage>($"sessions/{id}/transcript?offset={offset}&limit={limit}", token);
    public Task<CollectionPage<SessionSnapshot>> ListArchiveAsync(int offset = 0, int limit = 50, CancellationToken token = default) => Get<CollectionPage<SessionSnapshot>>($"archive?offset={offset}&limit={limit}", token);
    public Task<CollectionPage<SearchHit>> SearchAsync(string query, int offset = 0, int limit = 50, CancellationToken token = default) => Get<CollectionPage<SearchHit>>($"archive/search?q={Uri.EscapeDataString(query)}&offset={offset}&limit={limit}", token);
    public Task<JobSnapshot> StartAnalysisAsync(AnalysisCommand command, CancellationToken token = default) => Send<JobSnapshot>(HttpMethod.Post, "analysis/jobs", command, token);
    public Task<JobSnapshot> GetJobAsync(Guid id, CancellationToken token = default) => Get<JobSnapshot>($"jobs/{id}", token);
    public Task<CollectionPage<JobSnapshot>> ListJobsAsync(int offset = 0, int limit = 50, CancellationToken token = default) => Get<CollectionPage<JobSnapshot>>($"jobs?offset={offset}&limit={limit}", token);
    public Task<JobSnapshot> CancelJobAsync(Guid id, CancellationToken token = default, bool confirmed = false)
        => Send<JobSnapshot>(HttpMethod.Post, $"jobs/{id}/cancel?confirmed={confirmed.ToString().ToLowerInvariant()}", null, token);
    public Task<AnalysisResult> GetAnalysisAsync(Guid id, CancellationToken token = default) => Get<AnalysisResult>($"sessions/{id}/analysis", token);
    public Task<IReadOnlyList<DerivedArtifact>> GetArtifactsAsync(Guid id, string kind, int offset = 0, int limit = 10, CancellationToken token = default) => Get<IReadOnlyList<DerivedArtifact>>($"sessions/{id}/artifacts?kind={Uri.EscapeDataString(kind)}&offset={offset}&limit={limit}", token);
    public Task<IReadOnlyList<DerivedArtifact>> GetArtifactsForSourcesAsync(Guid id, string kind, IReadOnlyList<SourceReference> sources, CancellationToken token = default)
        => Send<IReadOnlyList<DerivedArtifact>>(HttpMethod.Post, $"sessions/{id}/artifacts/query", new ArtifactSourcesQuery(kind, sources), token);
    public Task<IReadOnlyList<ProcessorStatus>> GetPostprocessingAsync(Guid id, CancellationToken token = default) => Get<IReadOnlyList<ProcessorStatus>>($"sessions/{id}/postprocessing", token);
    public Task<IReadOnlyList<PanelDefinition>> ListPanelsAsync(string screen = "session", CancellationToken token = default) => Get<IReadOnlyList<PanelDefinition>>($"panels?screen={Uri.EscapeDataString(screen)}", token);
    public Task<IReadOnlyList<PanelSnapshot>> ReadPanelsAsync(PanelReadCommand command, CancellationToken token = default)
        => Send<IReadOnlyList<PanelSnapshot>>(HttpMethod.Post, "panels/read", command, token);
    public Task<PanelSnapshot> GetPanelAsync(string id, string screen = "session", Guid? sessionId = null, CancellationToken token = default) => Get<PanelSnapshot>($"panels/{Uri.EscapeDataString(id)}?screen={Uri.EscapeDataString(screen)}&sessionId={sessionId}", token);
    public Task<JsonElement> InvokePanelActionAsync(string id, PanelActionCommand command, CancellationToken token = default) => Send<JsonElement>(HttpMethod.Post, $"panels/{Uri.EscapeDataString(id)}/actions", command, token);
    public Task<IReadOnlyList<SessionQueryDefinition>> ListSessionQueriesAsync(CancellationToken token = default)
        => Get<IReadOnlyList<SessionQueryDefinition>>("queries", token);
    public Task<JsonElement> ReadSessionQueryAsync(string id, Guid sessionId, CancellationToken token = default)
        => Get<JsonElement>($"queries/{Uri.EscapeDataString(id)}?sessionId={sessionId}", token);
    public Task<IReadOnlyList<OperationDefinition>> ListOperationsAsync(CancellationToken token = default)
        => Get<IReadOnlyList<OperationDefinition>>("operations", token);
    public Task<OperationDefinition> DescribeOperationAsync(string id, CancellationToken token = default)
        => Get<OperationDefinition>($"operations/{Uri.EscapeDataString(id)}", token);
    public Task<JsonElement> InvokeOperationAsync(string id, OperationInvocation invocation, CancellationToken token = default)
        => Send<JsonElement>(HttpMethod.Post, $"operations/{Uri.EscapeDataString(id)}/invoke", invocation, token, TimeSpan.FromMinutes(5));
    public Task<ConfigurationSnapshot> GetConfigurationAsync(CancellationToken token = default) => Get<ConfigurationSnapshot>("config", token);
    public async Task<RecognitionPreviewResult> PreviewAsync(string path, RecognitionPreviewOptions options, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ValidateRange();
        var imported = await ImportWavAsync(path, token);
        return await Send<RecognitionPreviewResult>(HttpMethod.Post, "previews", new RecognitionPreviewCommand(imported.Id, options),
            token, TimeSpan.FromMinutes(5));
    }
    public async Task<ConfigurationSnapshot> SavePreviewAsync(RecognitionPreviewResult result, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        result.ValidateForSave();
        var current = await GetConfigurationAsync(token);
        if (current.Revision is null)
            throw new SonatryException("unsupported", "This server cannot save preview variants with revision checks. Update Sonatry before saving.");
        return await Send<ConfigurationSnapshot>(HttpMethod.Put, "config",
            new ConfigurationUpdate(result.Options.Configuration) { ExpectedRevision = result.Options.BaseRevision }, token);
    }
    public Task<ConfigurationSnapshot> PutConfigurationAsync(HostConfiguration configuration, string expectedRevision, bool reload = false, CancellationToken token = default)
        => Send<ConfigurationSnapshot>(HttpMethod.Put, "config", new ConfigurationUpdate(configuration, reload) { ExpectedRevision = expectedRevision }, token);
    public Task<ConfigurationSnapshot> MutateConfigurationAsync(ConfigurationMutation mutation, CancellationToken token = default) => Send<ConfigurationSnapshot>(HttpMethod.Post, "config/mutations", mutation, token);
    public Task<ConfigurationSnapshot> ReloadAsync(CancellationToken token = default) => Send<ConfigurationSnapshot>(HttpMethod.Post, "config/reload", null, token);
    public Task<IReadOnlyList<string>> ListCredentialsAsync(CancellationToken token = default) => Get<IReadOnlyList<string>>("credentials", token);
    public Task<JsonElement> SetCredentialAsync(string name, string value, CancellationToken token = default) => Send<JsonElement>(HttpMethod.Put, $"credentials/{Uri.EscapeDataString(name)}", new CredentialSetCommand(value), token);
    public Task<JsonElement> RemoveCredentialAsync(string name, CancellationToken token = default, bool confirmed = false)
        => Send<JsonElement>(HttpMethod.Delete, $"credentials/{Uri.EscapeDataString(name)}?confirmed={confirmed.ToString().ToLowerInvariant()}", null, token);
    public Task<string> GetNotesAsync(Guid id, CancellationToken token = default) => Get<string>($"archive/{id}/notes", token);
    public Task<MeetingNotesSnapshot> GetNotesSnapshotAsync(Guid id, CancellationToken token = default) => Get<MeetingNotesSnapshot>($"archive/{id}/notes/snapshot", token);
    public Task<MeetingNotesSnapshot> SetNotesAsync(Guid id, string text, int expectedRevision, CancellationToken token = default)
        => Send<MeetingNotesSnapshot>(HttpMethod.Put, $"archive/{id}/notes", new TextUpdate(text) { ExpectedRevision = expectedRevision }, token);
    public Task<DerivedArtifact> EditDraftAsync(Guid id, string text, int expectedRevision, CancellationToken token = default)
        => Send<DerivedArtifact>(HttpMethod.Put, $"archive/{id}/draft", new TextUpdate(text) { ExpectedRevision = expectedRevision }, token);
    public Task<DerivedArtifact> EditGoalAsync(Guid id, string goal, string status, int expectedRevision, CancellationToken token = default)
        => Send<DerivedArtifact>(HttpMethod.Put, $"archive/{id}/goals", new GoalUpdate(goal, status) { ExpectedRevision = expectedRevision }, token);
    public Task<IReadOnlyList<Obligation>> ListObligationsAsync(int offset = 0, int limit = 100, CancellationToken token = default) => Get<IReadOnlyList<Obligation>>($"obligations?offset={offset}&limit={limit}", token);
    public Task<IReadOnlyList<Obligation>> GetTaskProposalsAsync(Guid sessionId, int offset = 0, int limit = 100, CancellationToken token = default)
        => Get<IReadOnlyList<Obligation>>($"sessions/{sessionId}/task-proposals?offset={offset}&limit={limit}", token);
    public Task<Obligation> ReviewTaskProposalAsync(Guid sessionId, Guid id, TaskProposalDecision decision, CancellationToken token = default)
        => Send<Obligation>(HttpMethod.Put, $"sessions/{sessionId}/task-proposals/{id}", decision, token);
    public Task<JsonElement> EditObligationAsync(ObligationUpdate update, CancellationToken token = default) => Send<JsonElement>(HttpMethod.Put, $"obligations/{update.Id}", update, token);
    public Task<JsonElement> GetAgendaAsync(CancellationToken token = default) => Get<JsonElement>("agenda", token);
    public Task<JsonElement> DeleteMeetingAsync(Guid id, CancellationToken token = default, bool confirmed = false)
        => Send<JsonElement>(HttpMethod.Delete, $"archive/{id}?confirmed={confirmed.ToString().ToLowerInvariant()}", null, token);
    public Task<IReadOnlyList<AudioTrackInfo>> GetAudioTracksAsync(Guid id, CancellationToken token = default) => Get<IReadOnlyList<AudioTrackInfo>>($"archive/{id}/audio", token);

    public async Task<ImportReceipt> ImportWavAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var source = File.OpenRead(path);
        return await ImportWavAsync(source, Path.GetFileName(path), cancellationToken);
    }
    public async Task<ImportReceipt> ImportWavAsync(Stream source, string name, CancellationToken cancellationToken = default)
    {
        using var deadline = Deadline(cancellationToken, TimeSpan.FromMinutes(5));
        using var request = await RequestAsync(HttpMethod.Post, "imports", deadline.Token);
        request.Headers.TryAddWithoutValidation("X-File-Name", Uri.EscapeDataString(Path.GetFileName(name)));
        request.Content = new StreamContent(source);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        return await Read<ImportReceipt>(await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token), deadline.Token);
    }
    public async Task<SessionSnapshot> StartFileAsync(string path, string? profileId = null, string? title = null, bool keepAudio = false, string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        var import = await ImportWavAsync(path, cancellationToken);
        return await CreateSessionAsync(new(import.Id, idempotencyKey ?? Guid.NewGuid().ToString("N"), profileId, title ?? Path.GetFileName(path), keepAudio), cancellationToken);
    }
    public Task DownloadAudioAsync(Guid id, string trackId, string outputPath, CancellationToken cancellationToken = default)
        => DownloadFileAsync($"archive/{id}/audio/{Uri.EscapeDataString(trackId)}", outputPath, cancellationToken);
    public Task DownloadAsync(Guid id, string outputPath, CancellationToken cancellationToken = default)
        => DownloadFileAsync($"downloads/{id}", outputPath, cancellationToken);
    private async Task DownloadFileAsync(string route, string outputPath, CancellationToken cancellationToken)
    {
        using var deadline = Deadline(cancellationToken, TimeSpan.FromMinutes(5));
        cancellationToken = deadline.Token;
        using var request = await RequestAsync(HttpMethod.Get, route, cancellationToken);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) await Throw(response, cancellationToken);
        outputPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var temporary = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 65536,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var output = new FileStream(temporary, options))
                await response.Content.CopyToAsync(output, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, outputPath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public async IAsyncEnumerable<SessionEventMessage> WatchSessionAsync(Guid id, long afterSequence = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        HttpResponseMessage headers;
        using (var deadline = Deadline(cancellationToken))
        {
            using var request = await RequestAsync(HttpMethod.Get, $"sessions/{id}/events?after={afterSequence}", deadline.Token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            headers = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        }
        using var response = headers;
        if (!response.IsSuccessStatusCode) await Throw(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        string eventName = "message"; long? sequence = null; var data = new System.Text.StringBuilder();
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length > 1048576 || data.Length > 1048576) throw new IOException("Event exceeds the response size limit.");
            if (line.Length == 0)
            {
                if (data.Length > 0)
                {
                    using var json = JsonDocument.Parse(data.ToString());
                    yield return new(eventName, sequence, json.RootElement.Clone());
                }
                eventName = "message"; sequence = null; data.Clear();
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal)) eventName = line[6..].Trim();
            else if (line.StartsWith("id:", StringComparison.Ordinal) && long.TryParse(line[3..].Trim(), out var parsed)) sequence = parsed;
            else if (line.StartsWith("data:", StringComparison.Ordinal)) data.AppendLine(line[5..].TrimStart());
        }
    }

    private Task<T> Get<T>(string route, CancellationToken cancellationToken) => Send<T>(HttpMethod.Get, route, null, cancellationToken);
    private async Task<T> Send<T>(HttpMethod method, string route, object? body, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        using var deadline = Deadline(cancellationToken, timeout);
        using var request = await RequestAsync(method, route, deadline.Token);
        if (body is not null) request.Content = JsonContent.Create(body, options: ApiJson.Options);
        return await Read<T>(await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token), deadline.Token);
    }
    private async ValueTask<HttpRequestMessage> RequestAsync(HttpMethod method, string route, CancellationToken cancellationToken)
    {
        var prefix = ClientInterface is null ? ApiPaths.PublicPrefix : await ClientPrefixAsync(cancellationToken);
        return CreateRequest(method, prefix + "/" + route);
    }

    private async ValueTask<string> ClientPrefixAsync(CancellationToken cancellationToken)
    {
        if (clientPrefix is { } known) return known;
        using var probe = CreateRequest(HttpMethod.Get, ApiPaths.ClientPrefix + ApiPaths.ClientProbe);
        using var response = await http.SendAsync(probe, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        // Negotiate with a read-only probe so a legacy host never receives a replayed write.
        if (response.StatusCode == HttpStatusCode.NotFound) return clientPrefix = ApiPaths.PublicPrefix;
        if (response.StatusCode == HttpStatusCode.NoContent) return clientPrefix = ApiPaths.ClientPrefix;
        if (!response.IsSuccessStatusCode) await Throw(response, cancellationToken);
        throw new IOException("The selected address did not return Sonatry client transport metadata.");
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(server, path.TrimStart('/')));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (ClientInterface is not null) request.Headers.Add(ApiPaths.ClientHeader, ClientInterface);
        return request;
    }
    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using (response)
        {
            if (!response.IsSuccessStatusCode) await Throw(response, cancellationToken);
            return JsonSerializer.Deserialize<T>(await ReadBytes(response.Content, 16777216, cancellationToken), ApiJson.Options) ?? throw new IOException("Server returned an empty JSON result.");
        }
    }
    private static async Task Throw(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ApiProblem? problem = null;
        try { problem = JsonSerializer.Deserialize<ApiProblem>(await ReadBytes(response.Content, 65536, cancellationToken), ApiJson.Options); }
        catch (JsonException) { }
        throw new SonatryClientException((int)response.StatusCode, problem ?? new("http_error", $"Sonatry returned HTTP {(int)response.StatusCode}.", ""));
    }
    private static async Task<byte[]> ReadBytes(HttpContent content, int maximum, CancellationToken token)
    {
        if (content.Headers.ContentLength > maximum) throw new IOException("Response exceeds the allowed size.");
        await using var input = await content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream(); var block = new byte[8192]; int read;
        while ((read = await input.ReadAsync(block, token)) > 0)
        {
            if (buffer.Length + read > maximum) throw new IOException("Response exceeds the allowed size.");
            buffer.Write(block, 0, read);
        }
        return buffer.ToArray();
    }
    private static CancellationTokenSource Deadline(CancellationToken token, TimeSpan? timeout = null)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        source.CancelAfter(timeout ?? TimeSpan.FromSeconds(30)); return source;
    }
    public void Dispose() { if (ownsClient) http.Dispose(); }
}
