using Sonatry.Notes;
using System.Text.Json;
using Sonatry.Analysis.Meetings;
using Sonatry.Application;
using Sonatry.Providers.OpenAICompatible;
using Sonatry.Storage.Sqlite;

namespace Sonatry.Cli;

internal static class AnalysisCommands
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("analyze SESSION_ID --archive PATH --llm-model MODEL [--provider-url http://127.0.0.1:8766/v1/ --goals-file FILE --scope local]");
        var options = CliOptions.Read(args, 2, ["--archive", "--llm-model", "--provider-url", "--goals-file", "--scope"]);
        if (!options.TryGetValue("--archive", out var path) || !options.TryGetValue("--llm-model", out var model))
            throw new ArgumentException("--archive and --llm-model are required.");
        using var archive = new SqliteMeetingArchive(path);
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var provider = new OpenAICompatibleProvider(http, new(new Uri(options.GetValueOrDefault("--provider-url", "http://127.0.0.1:8766/v1/")), model));
        var analyzer = new MeetingAnalyzer(provider);
        var service = new MeetingAnalysisService(archive, archive, analyzer);
        var goals = options.TryGetValue("--goals-file", out var goalsFile) ? JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(goalsFile)) ?? [] : [];
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += onCancel;
        try
        {
            var artifact = await service.AnalyzeAsync(Guid.Parse(args[1]), options.GetValueOrDefault("--scope", "local"), goals, cancellation.Token);
            Console.WriteLine(JsonSerializer.Serialize(artifact, TranscriptExport.JsonOptions));
            return 0;
        }
        catch (OperationCanceledException) { return 130; }
        finally { Console.CancelKeyPress -= onCancel; }
    }
}
