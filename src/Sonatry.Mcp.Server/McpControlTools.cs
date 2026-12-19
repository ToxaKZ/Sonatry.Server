using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;
using Sonatry.Api;

namespace Sonatry.Server;

[McpServerToolType]
public sealed class McpControlTools(ServerOperations operations, IHttpContextAccessor http)
{
    private AccessIdentity Actor => RequestSecurity.Identity(http.HttpContext ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401));

    [McpServerTool(Name = "sonatry_create_session", ReadOnly = false, Idempotent = true, OpenWorld = false), Description("Start a WAV session from an already managed import ID. Requires read and control permissions and a stable idempotency key. No arbitrary filesystem path is accepted.")]
    public string CreateSession(Guid importId, string idempotencyKey, string? profileId = null, string? title = null, bool keepAudio = false)
        => McpResults.Read(() => operations.CreateSession(Actor, new(importId, idempotencyKey, profileId, title, keepAudio)));

    [McpServerTool(Name = "sonatry_cancel_session", ReadOnly = false, Idempotent = true, OpenWorld = false), Description("Cancel one existing session after the user confirms this specific action; set confirmed to true. Other sessions keep running. Requires control permission.")]
    public Task<string> CancelSession(Guid sessionId, bool confirmed = false) => McpResults.ReadAsync(async () => await operations.CancelSessionAsync(Actor, sessionId, confirmed));

    [McpServerTool(Name = "sonatry_stop_session", ReadOnly = false, Idempotent = true, OpenWorld = false), Description("Gracefully stop a recording source and drain buffered speech before completing the selected session. Requires control permission.")]
    public Task<string> StopSession(Guid sessionId) => McpResults.ReadAsync(async () => await operations.StopSessionAsync(Actor, sessionId));

    [McpServerTool(Name = "sonatry_request_capture_permission", ReadOnly = false, OpenWorld = true), Description("Explicitly request the OS permission for a configured audio source. May open a system dialog. Requires control permission; does not record audio.")]
    public Task<string> RequestCapturePermission(string sourceId, CancellationToken cancellationToken)
        => McpResults.ReadAsync(async () => await operations.RequestCapturePermission(Actor, sourceId, cancellationToken));

    [McpServerTool(Name = "sonatry_start_capture", ReadOnly = false, Idempotent = true, OpenWorld = true), Description("Explicitly start recording selected audio devices in a new session, potentially opening an OS permission dialog. Requires read and control permissions and a stable idempotency key. Only call when the user requests recording.")]
    public Task<string> StartCapture(
        [Description("Select sourceId and deviceId returned by sonatry_capture, with a distinct trackId for each. Select each source at most once. Use microphone and system sources together for both sides of an online meeting.")] AudioCaptureSelection[] selections,
        [Description("A stable unique key for this recording request. Reuse it when retrying the same request so the recording is not started twice.")] string idempotencyKey,
        [Description("Profile ID from sonatry_capabilities. The capture profile uses five-second ASR chunks; do not choose a profile with remote postprocessors unless the user intends that processing.")] string? profileId = null,
        string? title = null, CancellationToken cancellationToken = default)
        => McpResults.ReadAsync(async () => await operations.StartCapture(Actor, new(selections, idempotencyKey, profileId, title), cancellationToken));

    [McpServerTool(Name = "sonatry_start_analysis", ReadOnly = false, Idempotent = true, OpenWorld = true), Description("Start whole-meeting analysis and return a job ID. May send the transcript to the configured remote LLM and incur costs. Requires explicitly enabled MCP control and control permission.")]
    public string StartAnalysis(Guid sessionId, string idempotencyKey, string[]? goals = null)
        => McpResults.Read(() => operations.StartAnalysis(Actor, new(sessionId, idempotencyKey, goals ?? [])));

    [McpServerTool(Name = "sonatry_cancel_job", ReadOnly = false, Idempotent = true, OpenWorld = false), Description("Cancel a processing job after the user confirms this specific action; set confirmed to true. Requires control permission.")]
    public string CancelJob(Guid jobId, bool confirmed = false) => McpResults.Read(() => operations.CancelJob(Actor, jobId, confirmed));
}
