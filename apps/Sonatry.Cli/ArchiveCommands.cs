using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Core;
using Sonatry.Storage.Sqlite;

namespace Sonatry.Cli;

internal static class ArchiveCommands
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2 || args[1] is not ("list" or "search" or "show" or "delete"))
            throw new ArgumentException("archive list|search QUERY|show ID|delete ID --archive PATH [--format json|markdown|srt|vtt --output PATH]");
        var needsValue = args[1] != "list";
        if (needsValue && args.Length < 3) throw new ArgumentException("Archive command requires query or ID.");
        var options = CliOptions.Read(args, needsValue ? 3 : 2, ["--archive", "--offset", "--limit", "--format", "--output"], args[1] == "delete" ? ["--confirm"] : []);
        if (args[1] == "delete" && !options.ContainsKey("--confirm"))
            throw new SonatryException("confirmation_required", "Deleting a meeting requires --confirm.");
        if (!options.TryGetValue("--archive", out var path)) throw new ArgumentException("--archive is required.");
        var services = new ServiceCollection();
        services.AddSonatryCore();
        services.AddSingleton<IMeetingArchive>(_ => new SqliteMeetingArchive(path));
        services.AddSingleton<ArchiveService>();
        await using var provider = services.BuildServiceProvider();
        var archive = provider.GetRequiredService<ArchiveService>();
        object? result = null;
        switch (args[1])
        {
            case "list": result = archive.List(options.Number("--offset", 0), options.Number("--limit", 50)); break;
            case "search": result = archive.Search(args[2], options.Number("--offset", 0), options.Number("--limit", 50)); break;
            case "show":
                return await ExportAsync(archive.Get(Guid.Parse(args[2])), options, TranscriptExport.JsonOptions);
            case "delete": await archive.DeleteAsync(Guid.Parse(args[2])); result = new { deleted = args[2] }; break;
        }
        Console.WriteLine(JsonSerializer.Serialize(result, TranscriptExport.JsonOptions));
        return 0;
    }

    public static async Task<int> ExportAsync(TranscriptDocument document, IReadOnlyDictionary<string, string> options, JsonSerializerOptions json)
    {
        var format = options.GetValueOrDefault("--format", "json");
        var path = options.GetValueOrDefault("--output");
        if (format == "json")
        {
            if (path is null) Console.WriteLine(JsonSerializer.Serialize(document, json));
            else await TranscriptExport.WriteJsonAsync(document, path);
        }
        else
        {
            if (path is null) Console.Write(TranscriptExport.Text(document, format));
            else await TranscriptExport.WriteTextAsync(document, format, path);
        }
        return 0;
    }
}
