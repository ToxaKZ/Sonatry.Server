using Microsoft.Extensions.DependencyInjection;
using Sonatry.Notes;
using System.Globalization;
using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Net.Host;

namespace Sonatry.Cli;

internal static class MeetingCommands
{
    public const string NotesUsage = "notes get SESSION_ID | notes set SESSION_ID --file PATH --revision N";
    public const string DraftUsage = "draft set SESSION_ID --file PATH --revision N";
    public const string GoalsUsage = "goals set SESSION_ID GOAL unknown|discussed|addressed --revision N";
    public const string ProposalsUsage = "task-proposals list SESSION_ID [--offset N --limit N] | task-proposals review SESSION_ID PROPOSAL_ID REVISION accepted|rejected";
    public const string ObligationsUsage = "obligations [list] [--offset N --limit N] | obligations edit ID REVISION STATUS TEXT [--owner OWNER --due DATE]";

    public static bool Handles(string command) => command is "notes" or "draft" or "goals" or "task-proposals" or "obligations";

    public static Task<object> RunAsync(string[] args, SonatryClient client) => RunAsync(args, client, null);
    public static Task<object> RunAsync(string[] args, HostRuntime runtime) => RunAsync(args, null, runtime);

    private static async Task<object> RunAsync(string[] args, SonatryClient? client, HostRuntime? runtime)
    {
        switch (args)
        {
            case ["notes", "get", var id]:
            {
                var sessionId = Guid.Parse(id);
                return client is null ? runtime!.Archive.GetNotesSnapshot(sessionId) : await client.GetNotesSnapshotAsync(sessionId);
            }
            case ["notes", "set", var id, ..]:
            {
                var sessionId = Guid.Parse(id);
                var options = CliOptions.Read(args, 3, ["--file", "--revision"]);
                if (!options.TryGetValue("--file", out var path)) throw new ArgumentException(NotesUsage);
                var text = await File.ReadAllTextAsync(path);
                var revision = Revision(options);
                return client is not null ? await client.SetNotesAsync(sessionId, text, revision)
                    : runtime!.Archive.UpdateNotes(sessionId, text, revision);
            }
            case ["draft", "set", var id, ..]:
            {
                var sessionId = Guid.Parse(id);
                var options = CliOptions.Read(args, 3, ["--file", "--revision"]);
                if (!options.TryGetValue("--file", out var path)) throw new ArgumentException(DraftUsage);
                var text = await File.ReadAllTextAsync(path);
                var revision = Revision(options);
                return client is null ? runtime!.Services.GetRequiredService<MeetingAnalysisService>().EditDraft(sessionId, text, revision) : await client.EditDraftAsync(sessionId, text, revision);
            }
            case ["goals", "set", var id, var goal, var status, ..]:
            {
                var sessionId = Guid.Parse(id);
                var options = CliOptions.Read(args, 5, ["--revision"]);
                var revision = Revision(options);
                return client is null ? runtime!.Services.GetRequiredService<MeetingAnalysisService>().EditGoal(sessionId, goal, status, revision) : await client.EditGoalAsync(sessionId, goal, status, revision);
            }
            case ["task-proposals", "list", var id, ..]:
            {
                var sessionId = Guid.Parse(id);
                var page = ReadPage(args, 3);
                return client is null
                    ? runtime!.Services.GetRequiredService<MeetingAnalysisService>().TaskProposals(sessionId, runtime.Configuration.ScopeId, page.Offset, page.Limit)
                    : await client.GetTaskProposalsAsync(sessionId, page.Offset, page.Limit);
            }
            case ["task-proposals", "review", var id, var proposal, var revision, var decision]:
            {
                var sessionId = Guid.Parse(id);
                var proposalId = Guid.Parse(proposal);
                var update = new TaskProposalDecision(int.Parse(revision, CultureInfo.InvariantCulture), decision);
                return client is null
                    ? runtime!.Services.GetRequiredService<MeetingAnalysisService>().ReviewTaskProposal(sessionId, runtime.Configuration.ScopeId, proposalId, update.Revision, update.Decision)
                    : await client.ReviewTaskProposalAsync(sessionId, proposalId, update);
            }
            case ["obligations", "edit", var id, var revision, var status, var text, ..]:
            {
                var options = CliOptions.Read(args, 6, ["--owner", "--due"]);
                var update = new ObligationUpdate(Guid.Parse(id), int.Parse(revision, CultureInfo.InvariantCulture), text,
                    options.GetValueOrDefault("--owner"), options.GetValueOrDefault("--due"), status);
                if (client is not null) return await client.EditObligationAsync(update);
                runtime!.Services.GetRequiredService<MeetingAnalysisService>().EditObligation(runtime.Configuration.ScopeId, update.Id, update.Revision,
                    update.Text, update.Owner, update.Due, update.Status);
                return new { saved = update.Id };
            }
            case ["obligations", "edit", ..]:
                throw new ArgumentException(ObligationsUsage);
            case ["obligations", ..]:
            {
                var page = ReadPage(args, args is ["obligations", "list", ..] ? 2 : 1);
                return client is null
                    ? runtime!.Services.GetRequiredService<MeetingAnalysisService>().Obligations(runtime.Configuration.ScopeId, page.Offset, page.Limit)
                    : await client.ListObligationsAsync(page.Offset, page.Limit);
            }
            default:
                throw new ArgumentException(args[0] switch
                {
                    "notes" => NotesUsage,
                    "draft" => DraftUsage,
                    "goals" => GoalsUsage,
                    _ => ProposalsUsage
                });
        }
    }

    private static (int Offset, int Limit) ReadPage(string[] args, int start)
    {
        var options = CliOptions.Read(args, start, ["--offset", "--limit"]);
        var offset = options.Number("--offset", 0);
        var limit = options.Number("--limit", 100);
        if (offset is < 0 or > int.MaxValue - 100 || limit is < 1 or > 100)
            throw new ArgumentException("Offset must be nonnegative and below 2147483548; limit 1–100.");
        return (offset, limit);
    }

    private static int Revision(Dictionary<string, string> options)
    {
        if (!options.TryGetValue("--revision", out var value) || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var revision))
            throw new ArgumentException("Provide --revision N from the current notes or analysis snapshot.");
        return revision;
    }
}
