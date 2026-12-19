using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using Sonatry.Api;

namespace Sonatry.Server;

public static class McpResults
{
    public static string Read(Func<object> action)
    {
        try
        {
            var json = JsonSerializer.Serialize(action(), ApiJson.Options);
            if (Encoding.UTF8.GetByteCount(json) > 65536) throw new McpException("response_limit: response exceeds 64 KiB; request a smaller page or use sonatry_segment for a text excerpt.");
            return json;
        }
        catch (Exception error) when (error is SonatryException or ServerException or ArgumentException or JsonException)
        {
            var mapped = ServerErrors.Map(error, Guid.NewGuid().ToString("N"));
            throw new McpException(mapped.Problem.Code + ": " + mapped.Problem.Message);
        }
    }
    public static async Task<string> ReadAsync(Func<Task<object>> action)
    {
        try { var value = await action(); return Read(() => value); }
        catch (Exception error) when (error is SonatryException or ServerException or ArgumentException or JsonException)
        { var mapped = ServerErrors.Map(error, Guid.NewGuid().ToString("N")); throw new McpException(mapped.Problem.Code + ": " + mapped.Problem.Message); }
    }
}
