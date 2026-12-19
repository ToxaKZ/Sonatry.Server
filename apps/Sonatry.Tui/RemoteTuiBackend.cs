using Sonatry.Api;
using System.Text.Json;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Presentation;

namespace Sonatry.Tui;

public sealed class RemoteTuiBackend(SonatryClient client, Uri server) : ITuiBackend, INotesBackend, IOperationBackend, ISegmentArtifactsBackend
{
    public string ConnectionLabel => "REMOTE " + server.Authority;
    public bool IsEmbedded => false;
    public Task<HostCapabilities> CapabilitiesAsync() => client.GetCapabilitiesAsync();
    public Task<IReadOnlyList<SessionSnapshot>> SessionsAsync() => client.ListSessionsAsync();
    public async Task<TranscriptPage> TranscriptAsync(Guid id, int offset = 0, int limit = 50)
    {
        try { return await client.GetTranscriptAsync(id, offset, limit); }
        catch (SonatryClientException error) when (error.StatusCode == 404 && error.Problem.Code == "not_found")
        {
            throw new SonatryException("not_found", error.Message, error);
        }
    }
    public async Task<IReadOnlyList<SessionSnapshot>> ArchiveAsync(int offset = 0, int limit = 50) => (await client.ListArchiveAsync(offset, limit)).Items;
    public async Task DeleteMeetingAsync(Guid id) => await client.DeleteMeetingAsync(id, confirmed: true);
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int offset = 0, int limit = 50) => (await client.SearchAsync(query, offset, limit)).Items;
    public Task<SessionSnapshot> StartFileAsync(string path, string profile, string title, bool keepAudio) => client.StartFileAsync(path, profile, title, keepAudio);
    public async Task StopAsync(Guid id) => await client.StopSessionAsync(id);
    public async Task CancelAsync(Guid id) => await client.CancelSessionAsync(id, confirmed: true);
    public Task<IReadOnlyList<AudioCaptureStatus>> CaptureAsync() => client.ListCaptureAsync();
    public Task<AudioCapturePermission> PermissionAsync(string sourceId) => client.RequestCapturePermissionAsync(sourceId);
    public Task<SessionSnapshot> StartCaptureAsync(string title, IReadOnlyList<AudioCaptureSelection> selections, string profile)
        => client.StartCaptureAsync(new(selections, Guid.NewGuid().ToString("N"), profile, title));
    public Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context) => PanelsAsync(context, default);
    public async Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context, CancellationToken token)
    {
        return await client.ReadPanelsAsync(new(context.Screen, context.SessionId)
        { Sources = context.Sources, SelectedSource = context.SelectedSource }, token);
    }
    public async Task InvokePanelAsync(string panelId, PanelContext context, PanelAction action, IReadOnlyDictionary<string, string> input)
        => await client.InvokePanelActionAsync(panelId, new(context.Screen, context.SessionId, action.Id, input, Confirmed: true)
        { Sources = context.Sources, SelectedSource = context.SelectedSource });
    public Task<ConfigurationSnapshot> ConfigurationAsync() => client.GetConfigurationAsync();
    public async Task MutateAsync(ConfigurationMutation mutation) => await client.MutateConfigurationAsync(mutation);
    public async Task ReloadAsync()
    {
        try { await client.ReloadAsync(); }
        catch (SonatryClientException error) { throw new SonatryException(error.Problem.Code, error.Message, error); }
    }
    public Task<RecognitionPreviewResult> PreviewAsync(string path, RecognitionPreviewOptions options, CancellationToken token = default)
        => client.PreviewAsync(path, options, token);
    public async Task SavePreviewAsync(RecognitionPreviewResult result, CancellationToken token = default)
        => await client.SavePreviewAsync(result, token);
    public Task<IReadOnlyList<string>> CredentialsAsync() => client.ListCredentialsAsync();
    public async Task SetCredentialAsync(string name, string value) => await client.SetCredentialAsync(name, value);
    public async Task RemoveCredentialAsync(string name) => await client.RemoveCredentialAsync(name, confirmed: true);
    public Task<string> NotesAsync(Guid id) => client.GetNotesAsync(id);
    public Task<MeetingNotesSnapshot> NotesSnapshotAsync(Guid id) => client.GetNotesSnapshotAsync(id);
    public async Task SetNotesAsync(Guid id, string text, int expectedRevision) => await client.SetNotesAsync(id, text, expectedRevision);
    public async Task<AnalysisResult> AnalysisAsync(Guid id)
    {
        try { return await client.GetAnalysisAsync(id); }
        catch (SonatryClientException error) when (error.StatusCode == 404) { throw new SonatryException("not_found", "У этой встречи пока нет сохранённого итога.", error); }
    }
    public async Task<IReadOnlyList<DerivedArtifact>> ArtifactsAsync(Guid id, string kind, int offset = 0, int limit = 50)
    {
        var result = new List<DerivedArtifact>();
        do
        {
            var count = Math.Min(10, limit - result.Count);
            var page = await client.GetArtifactsAsync(id, kind, checked(offset + result.Count), count);
            result.AddRange(page);
            if (page.Count < count) break;
        } while (result.Count < limit);
        return result;
    }
    public Task<IReadOnlyList<DerivedArtifact>> ArtifactsForSourcesAsync(Guid sessionId, string kind, IReadOnlyList<SourceReference> sources, CancellationToken token = default)
        => client.GetArtifactsForSourcesAsync(sessionId, kind, sources, token);
    public Task<JobSnapshot> StartAnalysisAsync(Guid id, IReadOnlyList<string> goals) => client.StartAnalysisAsync(new(id, Guid.NewGuid().ToString("N"), goals));
    public async Task<IReadOnlyList<JobSnapshot>> JobsAsync()
    {
        try { return (await client.ListJobsAsync(limit: 100)).Items; }
        catch (SonatryClientException error) when (error.StatusCode == 404) { return []; }
    }
    public Task<JobSnapshot> CancelJobAsync(Guid id) => client.CancelJobAsync(id, confirmed: true);
    public async Task EditDraftAsync(Guid id, string text, int expectedRevision) => await client.EditDraftAsync(id, text, expectedRevision);
    public async Task EditGoalAsync(Guid id, string goal, string status, int expectedRevision) => await client.EditGoalAsync(id, goal, status, expectedRevision);
    public Task<IReadOnlyList<Obligation>> ObligationsAsync() => client.ListObligationsAsync();
    public async Task<IReadOnlyList<Obligation>> TaskProposalsAsync(Guid id, int offset, int limit)
    {
        try { return await client.GetTaskProposalsAsync(id, offset, limit); }
        catch (SonatryClientException error) when (error.StatusCode == 404)
        {
            throw new SonatryException("unsupported", "Для проверки предложений задач нужен обновлённый сервер Sonatry.", error);
        }
    }
    public Task<Obligation> ReviewTaskProposalAsync(Guid sessionId, Guid id, TaskProposalDecision decision)
        => client.ReviewTaskProposalAsync(sessionId, id, decision);
    public async Task EditObligationAsync(ObligationUpdate update) => await client.EditObligationAsync(update);
    public Task<JsonElement> AgendaAsync() => client.GetAgendaAsync();
    public async Task<IReadOnlyList<OperationDefinition>> OperationsAsync(CancellationToken token = default)
    {
        try { return await client.ListOperationsAsync(token); }
        catch (SonatryClientException error) when (error.StatusCode == 404)
        {
            throw new SonatryException("unsupported", "Для общего каталога операций нужен обновлённый сервер Sonatry.", error);
        }
    }
    public Task<JsonElement> InvokeOperationAsync(string id, OperationInvocation invocation, CancellationToken token = default)
        => client.InvokeOperationAsync(id, invocation, token);
    public bool CanTransferFiles => true;
    public Task<ImportReceipt> ImportWavAsync(string path, CancellationToken token = default) => client.ImportWavAsync(path, token);
    public Task DownloadAsync(Guid id, string path, CancellationToken token = default) => client.DownloadAsync(id, path, token);
    public async Task<IReadOnlyList<string>> AudioTracksAsync(Guid id) => (await client.GetAudioTracksAsync(id)).Select(track => track.TrackId).ToArray();
    public Task DownloadAudioAsync(Guid id, string trackId, string path) => client.DownloadAudioAsync(id, trackId, path);
    public ValueTask DisposeAsync() { client.Dispose(); return ValueTask.CompletedTask; }
}
