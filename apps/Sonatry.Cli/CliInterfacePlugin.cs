using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry;
using Sonatry.Application;
using Sonatry.Core;
using Sonatry.Net;
using Sonatry.Storage.Sqlite;
using Sonatry.Client;

namespace Sonatry.Cli;

public sealed class CliInterfacePlugin : IClientInterfacePlugin
{
    public string Id => "cli";

    public async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            Console.WriteLine("sonatry transcribe FILE --model GGML_PATH [--profile local] [--language auto|en|ru] [--output FILE.json] [--archive PATH --keep-audio]");
            Console.WriteLine("sonatry archive list|search QUERY|show ID|delete ID --archive PATH [--offset N --limit N --format json|markdown|srt|vtt --output PATH] (delete requires --confirm)");
            Console.WriteLine("sonatry analyze SESSION_ID --archive PATH --llm-model MODEL [--provider-url URL --goals-file FILE --scope local]");
            Console.WriteLine("sonatry config|plugins|profiles COMMAND --config PATH; transcribe|analyze|archive|analysis|segments|agenda --config PATH");
            Console.WriteLine("sonatry " + OperationCommands.Usage + " --config PATH [--server URL]");
            Console.WriteLine("sonatry config interface enable|disable ID --config PATH [--server URL] (HTTP takes effect immediately with a connected server)");
            Console.WriteLine("Meeting and panel commands accept --config PATH [--server URL]:");
            Console.WriteLine(MeetingCommands.NotesUsage);
            Console.WriteLine(MeetingCommands.DraftUsage);
            Console.WriteLine(MeetingCommands.GoalsUsage);
            Console.WriteLine(MeetingCommands.ProposalsUsage);
            Console.WriteLine(MeetingCommands.ObligationsUsage + " (omitting --owner or --due clears that field)");
            Console.WriteLine(PanelCommands.Usage);
            Console.WriteLine(PreviewCommands.Usage + " --config PATH [--server URL]");
            Console.WriteLine(PreviewCommands.SaveUsage);
            Console.WriteLine("sonatry credentials list|set NAME|remove NAME --config PATH (remove requires --confirm; concealed prompt/stdin, no secret argument)");
            Console.WriteLine("Connect to an existing host: --server URL --config PATH [--token-credential sonatry-host-owner]");
            Console.WriteLine("sonatry capture list|permission SOURCE_ID|start SOURCE_ID DEVICE_ID [SOURCE_ID DEVICE_ID ...] --config PATH [--server URL --profile capture]");
            Console.WriteLine("sonatry sessions list|get ID|stop ID|cancel ID --server URL --config PATH (cancel requires --confirm)");
            Console.WriteLine("sonatry queries [--server URL] --config PATH (list plugin commands)");
            Console.WriteLine("sonatry MODULE_COMMAND SESSION_ID [--server URL] --config PATH");
            return 0;
        }
        try
        {
            if (args.Contains("--server")) return await ConnectedCommands.RunAsync(args);
            if (args.Contains("--config") || args[0] is "config" or "plugins" or "profiles" or "credentials") return await ConfiguredCommands.RunAsync(args);
            if (args[0] == "archive") return await ArchiveCommands.RunAsync(args);
            if (args[0] == "analyze") return await AnalysisCommands.RunAsync(args);
            if (args[0] != "transcribe" || args.Length < 2)
                throw new ArgumentException("Expected: transcribe FILE --model GGML_PATH. Use --help.");
            var options = CliOptions.Read(args, 2, ["--model", "--profile", "--language", "--output", "--archive"], ["--keep-audio"]);
            if (!options.TryGetValue("--model", out var modelPath)) throw new ArgumentException("--model is required; models are never downloaded implicitly.");
            var profileId = options.GetValueOrDefault("--profile", "local");
            if (profileId is not ("local" or "local-vad")) throw new ArgumentException("Registered profiles: local, local-vad.");
            var services = new ServiceCollection();
            services.AddSonatryCore();
            services.AddSingleton(new NativeCoreConfiguration(new EngineConfiguration(new Dictionary<string, CorePlugin>
            {
                ["wav"] = new("wav", new()), ["fixed"] = new("fixed", new()), ["energy-vad"] = new("energy-vad", new()),
                ["whisper"] = new("whisper", new() { ["modelPath"] = Path.GetFullPath(modelPath) })
            })));
            if (options.TryGetValue("--archive", out var archivePath))
                services.AddSingleton<IMeetingArchive>(_ => new SqliteMeetingArchive(archivePath));
            services.AddSingleton<SessionService>();
            await using var provider = services.BuildServiceProvider();
            var client = provider.GetRequiredService<SessionService>();
            var session = client.Create(new(Path.GetFileName(args[1]), [new("file", "wav", args[1])],
                new(Id: profileId, Language: options.GetValueOrDefault("--language", "auto"),
                    SegmenterId: profileId == "local-vad" ? "energy-vad" : "fixed")), options.ContainsKey("--keep-audio"));
            await using var events = session.Subscribe();
            var progress = Task.Run(async () =>
            {
                await foreach (var item in events.ReadAllAsync())
                    if (item.Type == "session.state") Console.Error.WriteLine(JsonSerializer.Serialize(item.Payload, TranscriptExport.JsonOptions));
            });
            ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; _ = client.CancelAsync(session.Id); };
            Console.CancelKeyPress += onCancel;
            try { session.Start(); await client.WaitForCompletionAsync(session.Id); await progress; }
            finally { Console.CancelKeyPress -= onCancel; }
            var document = client.GetTranscript(session.Id);
            if (options.TryGetValue("--output", out var output)) await TranscriptExport.WriteJsonAsync(document, output);
            else Console.WriteLine(JsonSerializer.Serialize(document, TranscriptExport.JsonOptions));
            if (session.Snapshot.Failure is { } failure) Console.Error.WriteLine($"{failure.Code}: {failure.Message}");
            return session.Snapshot.State switch { SessionState.Completed => 0, SessionState.Canceled => 130, _ => 1 };
        }
        catch (OperationCanceledException) { return 130; }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException or IOException or SonatryException or SonatryClientException or HttpRequestException or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(error.Message);
            return error is ArgumentException or FormatException or OverflowException ? 2 : 1;
        }
    }
}
