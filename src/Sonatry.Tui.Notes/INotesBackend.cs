using System.Text.Json;
using Sonatry.Api;

namespace Sonatry.Tui;

public interface INotesBackend
{
    Task<string> NotesAsync(Guid id);
    Task<MeetingNotesSnapshot> NotesSnapshotAsync(Guid id);
    Task SetNotesAsync(Guid id, string text, int expectedRevision);
    Task<AnalysisResult> AnalysisAsync(Guid id);
    Task<JobSnapshot> StartAnalysisAsync(Guid id, IReadOnlyList<string> goals);
    Task EditDraftAsync(Guid id, string text, int expectedRevision);
    Task EditGoalAsync(Guid id, string goal, string status, int expectedRevision);
    Task<IReadOnlyList<Obligation>> ObligationsAsync();
    Task EditObligationAsync(ObligationUpdate update);
    Task<IReadOnlyList<Obligation>> TaskProposalsAsync(Guid id, int offset, int limit);
    Task<Obligation> ReviewTaskProposalAsync(Guid sessionId, Guid id, TaskProposalDecision decision);
    Task<JsonElement> AgendaAsync();
}
