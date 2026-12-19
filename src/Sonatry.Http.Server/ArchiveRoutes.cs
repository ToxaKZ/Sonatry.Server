using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sonatry.Api;

namespace Sonatry.Server;

public static class ArchiveRoutes
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/archive", (HttpContext c, ServerOperations o, int offset = 0, int limit = 50) => o.Archive(RequestSecurity.Identity(c), offset, limit));
        api.MapGet("/archive/search", (HttpContext c, string q, ServerOperations o, int offset = 0, int limit = 50) => o.Search(RequestSecurity.Identity(c), q, offset, limit));
        api.MapDelete("/archive/{id:guid}", async (HttpContext c, Guid id, ServerOperations o, bool confirmed = false) => { await o.DeleteMeeting(RequestSecurity.Identity(c), id, confirmed); return new { deleted = id }; });
        api.MapGet("/archive/{id:guid}/notes", (HttpContext c, Guid id, ServerOperations o) => Results.Json(o.Notes(RequestSecurity.Identity(c), id)));
        api.MapGet("/archive/{id:guid}/notes/snapshot", (HttpContext c, Guid id, ServerOperations o) => o.NotesSnapshot(RequestSecurity.Identity(c), id));
        api.MapPut("/archive/{id:guid}/notes", (HttpContext c, Guid id, TextUpdate input, ServerOperations o) => o.SetNotes(RequestSecurity.Identity(c), id, input.Text, input.ExpectedRevision));
        api.MapPut("/archive/{id:guid}/draft", (HttpContext c, Guid id, TextUpdate input, ServerOperations o) => o.EditDraft(RequestSecurity.Identity(c), id, input.Text, input.ExpectedRevision));
        api.MapPut("/archive/{id:guid}/goals", (HttpContext c, Guid id, GoalUpdate input, ServerOperations o) => o.EditGoal(RequestSecurity.Identity(c), id, input));
        api.MapGet("/obligations", (HttpContext c, ServerOperations o, int offset = 0, int limit = 100) => o.Obligations(RequestSecurity.Identity(c), offset, limit));
        api.MapPut("/obligations/{id:guid}", (HttpContext c, Guid id, ObligationUpdate input, ServerOperations o) => { o.EditObligation(RequestSecurity.Identity(c), id, input); return new { saved = id }; });
        api.MapGet("/sessions/{sessionId:guid}/task-proposals", (HttpContext c, Guid sessionId, ServerOperations o, int offset = 0, int limit = 100) =>
            o.TaskProposals(RequestSecurity.Identity(c), sessionId, offset, limit));
        api.MapPut("/sessions/{sessionId:guid}/task-proposals/{id:guid}", (HttpContext c, Guid sessionId, Guid id, TaskProposalDecision input, ServerOperations o) =>
            o.ReviewTaskProposal(RequestSecurity.Identity(c), sessionId, id, input));
        api.MapGet("/agenda", (HttpContext c, ServerOperations o) => o.Agenda(RequestSecurity.Identity(c)));
        api.MapGet("/archive/{id:guid}/audio", (HttpContext c, Guid id, ServerOperations o) => o.Audio(RequestSecurity.Identity(c), id));
        api.MapGet("/archive/{id:guid}/audio/{trackId}", (HttpContext c, Guid id, string trackId, ServerOperations o) =>
            Results.File(o.AudioPath(RequestSecurity.Identity(c), id, trackId), "audio/wav", enableRangeProcessing: true));
    }
}
