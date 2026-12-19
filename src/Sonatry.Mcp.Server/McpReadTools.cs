using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;

namespace Sonatry.Server;

[McpServerToolType]
public sealed class McpReadTools(ServerOperations operations, IHttpContextAccessor http)
{
    private AccessIdentity Actor => RequestSecurity.Identity(http.HttpContext ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401));

    [McpServerTool(Name = "sonatry_capabilities", ReadOnly = true, OpenWorld = false), Description("Read capabilities and supported profiles of the existing Sonatry host. Does not start another host.")]
    public string Capabilities() => McpResults.Read(() => operations.Capabilities(Actor));

    [McpServerTool(Name = "sonatry_sessions", ReadOnly = true, OpenWorld = false), Description("List live sessions belonging to this host.")]
    public string Sessions() => McpResults.Read(() => operations.Sessions(Actor));

    [McpServerTool(Name = "sonatry_session", ReadOnly = true, OpenWorld = false), Description("Read a live or saved meeting's status and metadata by session ID.")]
    public string Session(Guid sessionId) => McpResults.Read(() => operations.Session(Actor, sessionId));

    [McpServerTool(Name = "sonatry_capture", ReadOnly = true, OpenWorld = false), Description("List capture source modules, exact device IDs, default devices and permission status. Use this to suggest microphone for an in-room meeting or microphone plus system audio for an online call. Return device choices to the user; discovery does not request permission or record audio.")]
    public Task<string> Capture(CancellationToken cancellationToken) => McpResults.ReadAsync(async () => await operations.Capture(Actor, cancellationToken));

    [McpServerTool(Name = "sonatry_archive", ReadOnly = true, OpenWorld = false), Description("List saved meetings with pagination. Maximum limit 100.")]
    public string Archive(int offset = 0, int limit = 20) => McpResults.Read(() => operations.Archive(Actor, offset, limit));

    [McpServerTool(Name = "sonatry_search", ReadOnly = true, OpenWorld = false), Description("Find saved transcript fragments by words. Results include session/segment IDs and timestamps.")]
    public string Search(string query, int offset = 0, int limit = 10) => McpResults.Read(() => operations.Search(Actor, query, offset, limit));

    [McpServerTool(Name = "sonatry_transcript", ReadOnly = true, OpenWorld = false), Description("Read a selected transcript page. For very large text use sonatry_segment; responses are limited to 64 KiB.")]
    public string Transcript(Guid sessionId, int offset = 0, int limit = 10) => McpResults.Read(() => operations.Transcript(Actor, sessionId, offset, limit));

    [McpServerTool(Name = "sonatry_segment", ReadOnly = true, OpenWorld = false), Description("Read an exact transcript segment with a bounded text excerpt and continuation offset.")]
    public string Segment(Guid sessionId, Guid segmentId, int textOffset = 0, int maxCharacters = 4000) => McpResults.Read(() => operations.Excerpt(Actor, sessionId, segmentId, textOffset, maxCharacters));

    [McpServerTool(Name = "sonatry_analysis", ReadOnly = true, OpenWorld = false), Description("Read the saved whole-meeting analysis and whether its source transcript has changed.")]
    public string Analysis(Guid sessionId) => McpResults.Read(() => operations.Analysis(Actor, sessionId));

    [McpServerTool(Name = "sonatry_job", ReadOnly = true, OpenWorld = false), Description("Read a processing job's actual state. Calling this never starts processing.")]
    public string Job(Guid jobId) => McpResults.Read(() => operations.Job(Actor, jobId));

    [McpServerTool(Name = "sonatry_jobs", ReadOnly = true, OpenWorld = false), Description("List persisted processing jobs, newest first, with bounded pagination. Maximum limit 100. Listing never starts processing.")]
    public string Jobs(int offset = 0, int limit = 20) => McpResults.Read(() => operations.Jobs(Actor, offset, limit));

    [McpServerTool(Name = "sonatry_artifacts", ReadOnly = true, OpenWorld = false), Description("Read derived segment-processing results for a plugin instance, with pagination (maximum 10).")]
    public string Artifacts(Guid sessionId, string kind, int offset = 0, int limit = 5) => McpResults.Read(() => operations.Artifacts(Actor, sessionId, kind, offset, limit));

    [McpServerTool(Name = "sonatry_postprocessing", ReadOnly = true, OpenWorld = false), Description("Read current status of segment postprocessors for the selected meeting.")]
    public string Postprocessing(Guid sessionId) => McpResults.Read(() => operations.Postprocessing(Actor, sessionId));

    [McpServerTool(Name = "sonatry_notes", ReadOnly = true, OpenWorld = false), Description("Read the saved notes of a meeting.")]
    public string Notes(Guid sessionId) => McpResults.Read(() => operations.NotesSnapshot(Actor, sessionId));

    [McpServerTool(Name = "sonatry_obligations", ReadOnly = true, OpenWorld = false), Description("List obligations in this workspace. Results include the current revision. Maximum limit 100.")]
    public string Obligations(int offset = 0, int limit = 20) => McpResults.Read(() => operations.Obligations(Actor, offset, limit));

    [McpServerTool(Name = "sonatry_task_proposals", ReadOnly = true, OpenWorld = false), Description("List a meeting's task proposals, including revisions and source transcript references. Maximum limit 100.")]
    public string TaskProposals(Guid sessionId, int offset = 0, int limit = 20) => McpResults.Read(() => operations.TaskProposals(Actor, sessionId, offset, limit));

    [McpServerTool(Name = "sonatry_agenda", ReadOnly = true, OpenWorld = false), Description("Read the agenda based on this workspace's obligations and open questions.")]
    public string Agenda() => McpResults.Read(() => operations.Agenda(Actor));

    [McpServerTool(Name = "sonatry_panels", ReadOnly = true, OpenWorld = false), Description("List plugin panels for a screen, for example session or follow-up.")]
    public string Panels(string screen = "session") => McpResults.Read(() => operations.Panels(Actor, screen));

    [McpServerTool(Name = "sonatry_panel", ReadOnly = true, OpenWorld = false), Description("Read a plugin panel's content and any actions currently available.")]
    public Task<string> Panel(string panelId, string screen = "session", Guid? sessionId = null,
        SourceReference[]? sources = null, SourceReference? selectedSource = null, CancellationToken cancellationToken = default)
        => McpResults.ReadAsync(async () => await operations.Panel(Actor, panelId, screen, sessionId, cancellationToken, sources, selectedSource));
}
