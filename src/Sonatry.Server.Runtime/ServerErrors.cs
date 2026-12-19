using Microsoft.AspNetCore.Http;
using Sonatry.Api;

namespace Sonatry.Server;

public static class ServerErrors
{
    public static (int Status, ApiProblem Problem) Map(Exception error, string correlationId)
    {
        var code = error is ServerException server ? server.Code : error is SonatryException domain ? domain.Code : "internal_error";
        var status = error switch
        {
            ServerException specific => specific.StatusCode,
            SonatryException { Code: "forbidden" } => 403,
            SonatryException { Code: "response_limit" } => 413,
            BadHttpRequestException bad => bad.StatusCode,
            Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException => 400,
            SonatryException { Code: "not_found" } => 404,
            SonatryException { Code: "event_history_unavailable" or "invalid_state" or "archive_in_use" or "jobs_in_use" or "settings_pending" or "revision_conflict" or "configuration_busy" or "preview_busy" or "host_busy" or "host_reloading" or "job_limit" or "command_ledger_full" or "idempotency_conflict" or "command_outcome_unknown" } => 409,
            SonatryException => 400,
            ArgumentException or FormatException or System.Text.Json.JsonException => 400,
            UnauthorizedAccessException => 403,
            _ => 500
        };
        var message = status == 500 ? "The host could not complete this operation. Use the correlation ID for diagnostics." : error.Message;
        return (status, new(code == "internal_error" && status == 400 ? "invalid_request" : code, message, correlationId, code == "event_history_unavailable"));
    }
}
