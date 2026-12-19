using System.Text.Json;

namespace Sonatry.Cli;

internal static class SessionQueryCommands
{
    public static async Task<object> RunAsync(string[] arguments, IReadOnlyList<SessionQueryDefinition> queries,
        Func<string, Guid, Task<JsonElement>> read)
    {
        if (arguments is ["queries"])
            return queries.Where(query => query.CliCommand is not null).ToArray();

        var command = queries.FirstOrDefault(query => query.CliCommand == arguments[0])
            ?? throw new ArgumentException($"Неизвестная команда «{arguments[0]}». Команда queries показывает команды модулей.");
        if (arguments.Length != 2 || !Guid.TryParse(arguments[1], out var sessionId))
            throw new ArgumentException($"Использование: {command.CliCommand} SESSION_ID.");
        return await read(command.Id, sessionId);
    }
}
