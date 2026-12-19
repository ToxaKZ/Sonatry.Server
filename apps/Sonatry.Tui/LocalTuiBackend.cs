using System.Text.Json;
using Sonatry.Application;
using Sonatry.Api;
using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Presentation;

namespace Sonatry.Tui;

// Presentation adapter over the same controls used by standalone and graphical hosts.
public sealed class LocalTuiBackend(ConfigurationService settings) : ITuiBackend, INotesBackend, IOperationBackend, ISegmentArtifactsBackend
{
    private HostControlService? control;
    private readonly InterfaceSettings activeInterfaces = InterfaceSettings.From(settings.Load());
    private HostControlService Control => control ??= new(RuntimeComposition.Create(settings.Load(), settings.Path, settings.ReadCatalog()),
        settings, configuration => RuntimeComposition.Create(configuration, settings.Path, settings.ReadCatalog()), new() { ActiveInterfaces = () => activeInterfaces });
    private HostOperations Actions => Control.Actions;
    private static HostIdentity Actor => HostIdentity.Local;
    public string ConnectionLabel => "LOCAL SDK · встроенный host";
    public bool IsEmbedded => true;
    public Task<HostCapabilities> CapabilitiesAsync() => Task.FromResult(Actions.Capabilities(Actor));
    public Task<IReadOnlyList<SessionSnapshot>> SessionsAsync() => Task.FromResult(Actions.Sessions(Actor));
    public Task<TranscriptPage> TranscriptAsync(Guid id, int offset = 0, int limit = 50) => Task.FromResult(Actions.Transcript(Actor, id, offset, limit));
    public Task<IReadOnlyList<SessionSnapshot>> ArchiveAsync(int offset = 0, int limit = 50) => Task.FromResult(Actions.Archive(Actor, offset, limit).Items);
    public Task DeleteMeetingAsync(Guid id) => Actions.DeleteMeeting(Actor, id, confirmed: true);
    public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int offset = 0, int limit = 50) => Task.FromResult(Actions.Search(Actor, query, offset, limit).Items);
    public Task<SessionSnapshot> StartFileAsync(string path, string profile, string title, bool keepAudio)
        => Task.FromResult(Actions.CreateSession(Actor, new(Control.RegisterInput(path), Guid.NewGuid().ToString(), profile, title, keepAudio)));
    public Task StopAsync(Guid id) => Actions.StopSessionAsync(Actor, id);
    public Task CancelAsync(Guid id) => Actions.CancelSessionAsync(Actor, id, confirmed: true);
    public Task<IReadOnlyList<AudioCaptureStatus>> CaptureAsync() => Actions.Capture(Actor, Control.Lifetime);
    public Task<AudioCapturePermission> PermissionAsync(string sourceId) => Actions.RequestCapturePermission(Actor, sourceId, Control.Lifetime);
    public Task<SessionSnapshot> StartCaptureAsync(string title, IReadOnlyList<AudioCaptureSelection> selections, string profile)
        => Actions.StartCapture(Actor, new(selections, Guid.NewGuid().ToString(), profile, title), Control.Lifetime);
    public Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context) => PanelsAsync(context, default);
    public Task<IReadOnlyList<PanelSnapshot>> PanelsAsync(PanelContext context, CancellationToken token)
        => Actions.ReadPanels(Actor, new(context.Screen, context.SessionId) { Sources = context.Sources, SelectedSource = context.SelectedSource }, token);
    public Task InvokePanelAsync(string panelId, PanelContext context, PanelAction action, IReadOnlyDictionary<string, string> input)
        => Actions.PanelAction(Actor, panelId, new(context.Screen, context.SessionId, action.Id, input, true) { Sources = context.Sources, SelectedSource = context.SelectedSource }, Control.Lifetime);
    public Task<ConfigurationSnapshot> ConfigurationAsync() => Task.FromResult(Actions.Configuration(Actor));
    public Task MutateAsync(ConfigurationMutation mutation) { Actions.MutateConfiguration(Actor, mutation); return Task.CompletedTask; }
    public Task ReloadAsync() => Actions.Reload(Actor);
    public Task<IReadOnlyList<string>> CredentialsAsync() => Task.FromResult(Actions.Credentials(Actor));
    public Task SetCredentialAsync(string name, string value) { Actions.SetCredential(Actor, name, value); return Task.CompletedTask; }
    public Task RemoveCredentialAsync(string name) { Actions.RemoveCredential(Actor, name, confirmed: true); return Task.CompletedTask; }
    public Task<string> NotesAsync(Guid id) => Task.FromResult(Actions.Notes(Actor, id));
    public Task<MeetingNotesSnapshot> NotesSnapshotAsync(Guid id) => Task.FromResult(Actions.NotesSnapshot(Actor, id));
    public Task SetNotesAsync(Guid id, string text, int expectedRevision) { Actions.SetNotes(Actor, id, text, expectedRevision); return Task.CompletedTask; }
    public Task<AnalysisResult> AnalysisAsync(Guid id) => Task.FromResult(Actions.Analysis(Actor, id));
    public Task<IReadOnlyList<DerivedArtifact>> ArtifactsAsync(Guid id, string kind, int offset = 0, int limit = 50)
    {
        var result = new List<DerivedArtifact>();
        do
        {
            var count = Math.Min(10, limit - result.Count);
            var page = Actions.Artifacts(Actor, id, kind, offset + result.Count, count);
            result.AddRange(page);
            if (page.Count < count) break;
        } while (result.Count < limit);
        return Task.FromResult<IReadOnlyList<DerivedArtifact>>(result);
    }
    public Task<IReadOnlyList<DerivedArtifact>> ArtifactsForSourcesAsync(Guid id, string kind, IReadOnlyList<SourceReference> sources, CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(Actions.ArtifactsForSources(Actor, id, kind, sources)); }
    public Task<JobSnapshot> StartAnalysisAsync(Guid id, IReadOnlyList<string> goals)
        => Task.FromResult(Actions.StartAnalysis(Actor, new(id, Guid.NewGuid().ToString(), goals)));
    public Task<IReadOnlyList<JobSnapshot>> JobsAsync() => Task.FromResult(Control.Jobs.List(0, BackgroundJobService.MaximumHistory));
    public Task<JobSnapshot> CancelJobAsync(Guid id) => Task.FromResult(Actions.CancelJob(Actor, id, confirmed: true));
    public Task EditDraftAsync(Guid id, string text, int expectedRevision) { Actions.EditDraft(Actor, id, text, expectedRevision); return Task.CompletedTask; }
    public Task EditGoalAsync(Guid id, string goal, string status, int expectedRevision) { Actions.EditGoal(Actor, id, new(goal, status) { ExpectedRevision = expectedRevision }); return Task.CompletedTask; }
    public Task<IReadOnlyList<Obligation>> ObligationsAsync() => Task.FromResult(Actions.Obligations(Actor, 0, 100));
    public Task<IReadOnlyList<Obligation>> TaskProposalsAsync(Guid id, int offset, int limit) => Task.FromResult(Actions.TaskProposals(Actor, id, offset, limit));
    public Task<Obligation> ReviewTaskProposalAsync(Guid sessionId, Guid id, TaskProposalDecision decision) => Task.FromResult(Actions.ReviewTaskProposal(Actor, sessionId, id, decision));
    public Task EditObligationAsync(ObligationUpdate update) { Actions.EditObligation(Actor, update.Id, update); return Task.CompletedTask; }
    public Task<JsonElement> AgendaAsync() => Task.FromResult(JsonSerializer.SerializeToElement(Actions.Agenda(Actor), ApiJson.Options));
    public Task<IReadOnlyList<OperationDefinition>> OperationsAsync(CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(Control.Operations.List(Actor.Permissions)); }
    public Task<JsonElement> InvokeOperationAsync(string id, OperationInvocation invocation, CancellationToken token = default)
        => Control.Operations.InvokeAsync(id, invocation, Actor.Permissions, Actor.Name, token);
    public Task<IReadOnlyList<string>> AudioTracksAsync(Guid id) => Task.FromResult<IReadOnlyList<string>>(Actions.Audio(Actor, id).Select(track => track.TrackId).ToArray());
    public Task DownloadAudioAsync(Guid id, string trackId, string path) { File.Copy(Actions.AudioPath(Actor, id, trackId), path, overwrite: true); return Task.CompletedTask; }
    public async Task<RecognitionPreviewResult> PreviewAsync(string path, RecognitionPreviewOptions options, CancellationToken token = default)
        => (await Control.Operations.InvokeAsync("preview.run", new(JsonSerializer.SerializeToElement(new RecognitionPreviewCommand(Control.RegisterInput(path), options), ApiJson.Options)), token: token)).Deserialize<RecognitionPreviewResult>(ApiJson.Options)!;
    public Task SavePreviewAsync(RecognitionPreviewResult result, CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); Actions.SavePreview(Actor, result); return Task.CompletedTask; }
    public async ValueTask DisposeAsync() { if (control is not null) await control.DisposeAsync(); }
}
