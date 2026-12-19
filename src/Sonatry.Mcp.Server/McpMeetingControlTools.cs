using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;

namespace Sonatry.Server;

[McpServerToolType]
public sealed class McpMeetingControlTools(ServerOperations operations, IHttpContextAccessor http)
{
    private AccessIdentity Actor => RequestSecurity.Identity(http.HttpContext ?? throw new ServerException("unauthorized", "HTTP identity is unavailable.", 401));

    [McpServerTool(Name = "sonatry_set_notes", ReadOnly = false, OpenWorld = false), Description("Replace notes using expectedRevision from sonatry_notes. A stale snapshot is rejected. Requires control permission.")]
    public string SetNotes(Guid sessionId, string text, int expectedRevision)
        => McpResults.Read(() => operations.SetNotes(Actor, sessionId, text, expectedRevision));

    [McpServerTool(Name = "sonatry_edit_draft", ReadOnly = false, OpenWorld = false), Description("Save an edited meeting follow-up draft locally using expectedRevision from the analysis artifact version. Requires control permission.")]
    public string EditDraft(Guid sessionId, string text, int expectedRevision) => McpResults.Read(() => operations.EditDraft(Actor, sessionId, text, expectedRevision));

    [McpServerTool(Name = "sonatry_edit_goal", ReadOnly = false, OpenWorld = false), Description("Set a goal's status to unknown, discussed, or addressed using expectedRevision from the analysis artifact version. Requires control permission.")]
    public string EditGoal(Guid sessionId, string goal, string status, int expectedRevision)
        => McpResults.Read(() => operations.EditGoal(Actor, sessionId, new(goal, status) { ExpectedRevision = expectedRevision }));

    [McpServerTool(Name = "sonatry_edit_obligation", ReadOnly = false, OpenWorld = false), Description("Edit an obligation. Use the current revision returned by sonatry_obligations. Requires control permission.")]
    public string EditObligation(Guid obligationId, int revision, string text, string status, string? owner = null, string? due = null) => McpResults.Read(() =>
    {
        operations.EditObligation(Actor, obligationId, new(obligationId, revision, text, owner, due, status));
        return new { saved = obligationId };
    });

    [McpServerTool(Name = "sonatry_review_task_proposal", ReadOnly = false, OpenWorld = false), Description("Accept or reject a task proposal after reviewing its source transcript references. Use the exact revision returned by sonatry_task_proposals and decision accepted or rejected. Requires control permission.")]
    public string ReviewTaskProposal(Guid sessionId, Guid proposalId, int revision, string decision)
        => McpResults.Read(() => operations.ReviewTaskProposal(Actor, sessionId, proposalId, new(revision, decision)));

    [McpServerTool(Name = "sonatry_panel_action", ReadOnly = false, OpenWorld = true), Description("Invoke an action currently declared by a plugin panel. Read the panel first. For actions requiring confirmation, set confirmed only after the user approves this specific action. Requires control permission.")]
    public Task<string> PanelAction(string panelId, string actionId, string screen = "session", Guid? sessionId = null,
        Dictionary<string, string>? input = null, bool confirmed = false, SourceReference[]? sources = null,
        SourceReference? selectedSource = null, CancellationToken cancellationToken = default)
        => McpResults.ReadAsync(async () =>
        {
            await operations.PanelAction(Actor, panelId, new(screen, sessionId, actionId, input ?? new(), confirmed)
            { Sources = sources ?? [], SelectedSource = selectedSource }, cancellationToken);
            return new { invoked = actionId };
        });

    [McpServerTool(Name = "sonatry_delete_meeting", ReadOnly = false, OpenWorld = false), Description("Delete a saved meeting and its retained audio. Set confirmed only after the user approves deletion of this exact meeting. Requires control permission.")]
    public Task<string> DeleteMeeting(Guid sessionId, bool confirmed = false) => McpResults.ReadAsync(async () =>
    {
        await operations.DeleteMeeting(Actor, sessionId, confirmed);
        return new { deleted = sessionId };
    });
}
