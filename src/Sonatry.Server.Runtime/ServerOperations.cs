using System.Text.Json;
using Sonatry.Api;
using Sonatry.Configuration;
using Sonatry.Core;
using Sonatry.Presentation;
using Sonatry.Net.Host;

namespace Sonatry.Server;

// Transport adapter; application behavior is owned by Sonatry.Net.Host.
public sealed class ServerOperations
{
    public ServerWorkspace Workspace { get; }
    private HostOperations Shared => Workspace.Control.Actions;
    public ServerOperations(ServerWorkspace workspace, ManagedImports imports, CommandLedger commands, AnalysisJobs jobs, ManagedDownloads? downloads = null)
    {
        Workspace = workspace;
        workspace.Control.Options.ResolveImport = imports.Resolve;
        workspace.Control.UseCommands(commands.Shared);
        workspace.Control.UseJobs(jobs.Shared);
        if (downloads is not null) workspace.Control.Options.AfterDelete = id => downloads.DeleteSessionAsync(id);
    }
    public HostCapabilities Capabilities(AccessIdentity actor) => Shared.Capabilities(new HostIdentity(actor.Name, actor.Permissions));
    public IReadOnlyList<SessionSnapshot> Sessions(AccessIdentity actor) => Shared.Sessions(new HostIdentity(actor.Name, actor.Permissions));
    public SessionSnapshot Session(AccessIdentity actor, Guid id) => Shared.Session(new HostIdentity(actor.Name, actor.Permissions), id);
    public SessionSnapshot CreateSession(AccessIdentity actor, CreateSessionCommand command) => Shared.CreateSession(new HostIdentity(actor.Name, actor.Permissions), command);
    public Task<SessionSnapshot> CancelSessionAsync(AccessIdentity actor, Guid id, bool confirmed = false) => Shared.CancelSessionAsync(new HostIdentity(actor.Name, actor.Permissions), id, confirmed);
    public Task<SessionSnapshot> StopSessionAsync(AccessIdentity actor, Guid id) => Shared.StopSessionAsync(new HostIdentity(actor.Name, actor.Permissions), id);
    public Task<IReadOnlyList<AudioCaptureStatus>> Capture(AccessIdentity actor, CancellationToken token) => Shared.Capture(new HostIdentity(actor.Name, actor.Permissions), token);
    public Task<AudioCapturePermission> RequestCapturePermission(AccessIdentity actor, string sourceId, CancellationToken token) => Shared.RequestCapturePermission(new HostIdentity(actor.Name, actor.Permissions), sourceId, token);
    public Task<SessionSnapshot> StartCapture(AccessIdentity actor, CreateCaptureCommand command, CancellationToken token) => Shared.StartCapture(new HostIdentity(actor.Name, actor.Permissions), command, token);
    public TranscriptPage Transcript(AccessIdentity actor, Guid id, int offset, int limit) => Shared.Transcript(new HostIdentity(actor.Name, actor.Permissions), id, offset, limit);
    public SegmentExcerpt Excerpt(AccessIdentity actor, Guid id, Guid segmentId, int textOffset, int maxCharacters) => Shared.Excerpt(new HostIdentity(actor.Name, actor.Permissions), id, segmentId, textOffset, maxCharacters);
    public CallSession LiveSession(AccessIdentity actor, Guid id) => Shared.LiveSession(new HostIdentity(actor.Name, actor.Permissions), id);
    public CollectionPage<SessionSnapshot> Archive(AccessIdentity actor, int offset, int limit) => Shared.Archive(new HostIdentity(actor.Name, actor.Permissions), offset, limit);
    public CollectionPage<SearchHit> Search(AccessIdentity actor, string query, int offset, int limit) => Shared.Search(new HostIdentity(actor.Name, actor.Permissions), query, offset, limit);
    public JobSnapshot StartAnalysis(AccessIdentity actor, AnalysisCommand command) => Shared.StartAnalysis(new HostIdentity(actor.Name, actor.Permissions), command);
    public JobSnapshot Job(AccessIdentity actor, Guid id) => Shared.Job(new HostIdentity(actor.Name, actor.Permissions), id);
    public CollectionPage<JobSnapshot> Jobs(AccessIdentity actor, int offset, int limit) => Shared.Jobs(new HostIdentity(actor.Name, actor.Permissions), offset, limit);
    public JobSnapshot CancelJob(AccessIdentity actor, Guid id, bool confirmed = false) => Shared.CancelJob(new HostIdentity(actor.Name, actor.Permissions), id, confirmed);
    public AnalysisResult Analysis(AccessIdentity actor, Guid id) => Shared.Analysis(new HostIdentity(actor.Name, actor.Permissions), id);
    public IReadOnlyList<DerivedArtifact> Artifacts(AccessIdentity actor, Guid id, string kind, int offset, int limit) => Shared.Artifacts(new HostIdentity(actor.Name, actor.Permissions), id, kind, offset, limit);
    public IReadOnlyList<DerivedArtifact> ArtifactsForSources(AccessIdentity actor, Guid id, string kind, IReadOnlyList<SourceReference> sources) => Shared.ArtifactsForSources(new HostIdentity(actor.Name, actor.Permissions), id, kind, sources);
    public IReadOnlyList<ProcessorStatus> Postprocessing(AccessIdentity actor, Guid id) => Shared.Postprocessing(new HostIdentity(actor.Name, actor.Permissions), id);
    public IReadOnlyList<PanelDefinition> Panels(AccessIdentity actor, string screen) => Shared.Panels(new HostIdentity(actor.Name, actor.Permissions), screen);
    public Task<PanelSnapshot> Panel(AccessIdentity actor, string id, string screen, Guid? sessionId, CancellationToken token,
        IReadOnlyList<SourceReference>? sources = null, SourceReference? selectedSource = null) => Shared.Panel(new HostIdentity(actor.Name, actor.Permissions), id, screen, sessionId, token, sources, selectedSource);
    public Task<IReadOnlyList<PanelSnapshot>> ReadPanels(AccessIdentity actor, PanelReadCommand command, CancellationToken token) => Shared.ReadPanels(new HostIdentity(actor.Name, actor.Permissions), command, token);
    public Task PanelAction(AccessIdentity actor, string id, PanelActionCommand command, CancellationToken token) => Shared.PanelAction(new HostIdentity(actor.Name, actor.Permissions), id, command, token);
    public IReadOnlyList<SessionQueryDefinition> ListSessionQueries(AccessIdentity actor) => Shared.ListSessionQueries(new HostIdentity(actor.Name, actor.Permissions));
    public Task<JsonElement> ReadSessionQueryAsync(AccessIdentity actor, string id, Guid sessionId, CancellationToken token) => Shared.ReadSessionQueryAsync(new HostIdentity(actor.Name, actor.Permissions), id, sessionId, token);
    public Task<JsonElement> ReadSessionQueryToolAsync(AccessIdentity actor, string tool, Guid sessionId, CancellationToken token) => Shared.ReadSessionQueryToolAsync(new HostIdentity(actor.Name, actor.Permissions), tool, sessionId, token);
    public ConfigurationSnapshot Configuration(AccessIdentity actor) => Shared.Configuration(new HostIdentity(actor.Name, actor.Permissions));
    public Task<RecognitionPreviewResult> PreviewAsync(AccessIdentity actor, Guid importId, RecognitionPreviewOptions options, CancellationToken token = default) => Shared.PreviewAsync(new HostIdentity(actor.Name, actor.Permissions), importId, options, token);
    public ConfigurationSnapshot SavePreview(AccessIdentity actor, RecognitionPreviewResult result) => Shared.SavePreview(new HostIdentity(actor.Name, actor.Permissions), result);
    public Task<ConfigurationSnapshot> PutConfiguration(AccessIdentity actor, ConfigurationUpdate update) => Shared.PutConfiguration(new HostIdentity(actor.Name, actor.Permissions), update);
    public ConfigurationSnapshot MutateConfiguration(AccessIdentity actor, ConfigurationMutation mutation) => Shared.MutateConfiguration(new HostIdentity(actor.Name, actor.Permissions), mutation);
    public Task<ConfigurationSnapshot> Reload(AccessIdentity actor) => Shared.Reload(new HostIdentity(actor.Name, actor.Permissions));
    public IReadOnlyList<string> Credentials(AccessIdentity actor) => Shared.Credentials(new HostIdentity(actor.Name, actor.Permissions));
    public void SetCredential(AccessIdentity actor, string name, string value) => Shared.SetCredential(new HostIdentity(actor.Name, actor.Permissions), name, value);
    public bool RemoveCredential(AccessIdentity actor, string name, bool confirmed = false) => Shared.RemoveCredential(new HostIdentity(actor.Name, actor.Permissions), name, confirmed);
    public string Notes(AccessIdentity actor, Guid id) => Shared.Notes(new HostIdentity(actor.Name, actor.Permissions), id);
    public MeetingNotesSnapshot NotesSnapshot(AccessIdentity actor, Guid id) => Shared.NotesSnapshot(new HostIdentity(actor.Name, actor.Permissions), id);
    public MeetingNotesSnapshot SetNotes(AccessIdentity actor, Guid id, string text, int? expectedRevision = null) => Shared.SetNotes(new HostIdentity(actor.Name, actor.Permissions), id, text, expectedRevision);
    public DerivedArtifact EditDraft(AccessIdentity actor, Guid id, string text, int? expectedRevision = null) => Shared.EditDraft(new HostIdentity(actor.Name, actor.Permissions), id, text, expectedRevision);
    public DerivedArtifact EditGoal(AccessIdentity actor, Guid id, GoalUpdate update) => Shared.EditGoal(new HostIdentity(actor.Name, actor.Permissions), id, update);
    public IReadOnlyList<Obligation> Obligations(AccessIdentity actor, int offset, int limit) => Shared.Obligations(new HostIdentity(actor.Name, actor.Permissions), offset, limit);
    public IReadOnlyList<Obligation> TaskProposals(AccessIdentity actor, Guid sessionId, int offset, int limit) => Shared.TaskProposals(new HostIdentity(actor.Name, actor.Permissions), sessionId, offset, limit);
    public Obligation ReviewTaskProposal(AccessIdentity actor, Guid sessionId, Guid id, TaskProposalDecision decision) => Shared.ReviewTaskProposal(new HostIdentity(actor.Name, actor.Permissions), sessionId, id, decision);
    public void EditObligation(AccessIdentity actor, Guid id, ObligationUpdate update) => Shared.EditObligation(new HostIdentity(actor.Name, actor.Permissions), id, update);
    public object Agenda(AccessIdentity actor) => Shared.Agenda(new HostIdentity(actor.Name, actor.Permissions));
    public Task DeleteMeeting(AccessIdentity actor, Guid id, bool confirmed = false) => Shared.DeleteMeeting(new HostIdentity(actor.Name, actor.Permissions), id, confirmed);
    public IReadOnlyList<AudioTrackInfo> Audio(AccessIdentity actor, Guid id) => Shared.Audio(new HostIdentity(actor.Name, actor.Permissions), id);
    public string AudioPath(AccessIdentity actor, Guid id, string trackId) => Shared.AudioPath(new HostIdentity(actor.Name, actor.Permissions), id, trackId);
}
