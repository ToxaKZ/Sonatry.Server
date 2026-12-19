using Sonatry.Notes;
using Sonatry.Composition;
using System.Text.Json;
using Sonatry.Application;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Microsoft.Extensions.DependencyInjection;

namespace Sonatry.Cli;

internal static class ConfiguredCommands
{
    public static async Task<int> RunAsync(string[] args)
    {
        var configIndex = Array.IndexOf(args, "--config");
        if (configIndex < 0 || configIndex + 1 == args.Length) throw new ArgumentException("--config PATH is required.");
        var path = Path.GetFullPath(args[configIndex + 1]);
        var input = args.Where((_, index) => index != configIndex && index != configIndex + 1).ToArray();
        if (input.Length == 0) throw new ArgumentException("Specify a command. Use --help.");
        var settings = RuntimeComposition.Configuration(path);
        if (File.Exists(path)) InterfaceSettings.From(settings.Load()).Require("cli");
        if (input[0] == "preview") return await PreviewCommands.RunAsync(input, settings);
        object? result = null;
        if (input[0] == "credentials")
        {
            var credentials = CredentialService.ForConfiguration(path);
            if (input.Length == 2 && input[1] == "list") result = credentials.ListNames();
            else if (input.Length == 3 && input[1] == "set")
            {
                var secret = await SecretPrompt.ReadAsync("Ключ (ввод скрыт): ");
                credentials.Set(input[2], secret);
                result = new { name = input[2], saved = true };
            }
            else if (input.Length >= 3 && input[1] == "remove")
            {
                var options = CliOptions.Read(input, 3, [], ["--confirm"]);
                if (!options.ContainsKey("--confirm")) throw new SonatryException("confirmation_required", "Removing a credential requires --confirm.");
                result = new { name = input[2], removed = credentials.Remove(input[2]) };
            }
            else throw new ArgumentException("credentials list|set NAME|remove NAME --config PATH. Values are read from concealed input or stdin, never arguments.");
        }
        else if (input[0] == "config")
        {
            if (input.Length == 2 && input[1] == "init") settings.Initialize(BuiltInPlugins.Defaults());
            else if (input.Length == 2 && input[1] == "show") result = settings.Load();
            else if (input.Length == 2 && input[1] == "validate")
            {
                await using var runtime = RuntimeComposition.Create(settings.Load(), path, settings.ReadCatalog());
                var profile = runtime.Configuration.Profiles[runtime.Configuration.ActiveProfile];
                var check = runtime.Host.CreateSession(new("Configuration validation", [new("check", runtime.Configuration.FileSourceId, "validation-only")], profile));
                foreach (var id in profile.Postprocessors ?? []) _ = runtime.Services.GetRequiredKeyedService<ISegmentPostprocessor>(id);
                await check.CancelAsync();
                result = new { valid = true, note = "Module/profile validation; no model, device, API key or remote reachability check." };
            }
            else if (input.Length == 4 && input[1] == "set") settings.SetHost(input[2], input[3]);
            else if (input is ["config", "interface", "enable" or "disable", var id]) settings.SetInterfaceEnabled(id, input[2] == "enable");
            else throw new ArgumentException("config init|show|validate|set KEY VALUE|interface enable|disable ID --config PATH");
        }
        else if (input[0] == "plugins")
        {
            if (input.Length == 2 && input[1] == "list") result = settings.ListPlugins();
            else if (input.Length == 2 && input[1] == "types") result = settings.ReadCatalog().Types.Values.Select(p => p.Definition);
            else if (input.Length == 4 && input[1] == "add") settings.AddPlugin(input[2], input[3]);
            else if (input.Length == 5 && input[1] == "set") settings.SetPlugin(input[2], input[3], input[4]);
            else if (input.Length == 3 && input[1] is "enable" or "disable") settings.EnablePlugin(input[2], input[1] == "enable");
            else if (input.Length == 3 && input[1] == "remove") settings.RemovePlugin(input[2]);
            else throw new ArgumentException("plugins list|types|add ID TYPE|set ID KEY VALUE|enable ID|disable ID|remove ID --config PATH");
        }
        else if (input[0] == "profiles")
        {
            if (input.Length == 2 && input[1] == "list") result = settings.Load().Profiles;
            else if (input.Length == 3 && input[1] == "add") settings.AddProfile(input[2]);
            else if (input.Length == 3 && input[1] == "use") settings.SetHost("activeProfile", input[2]);
            else if (input.Length == 5 && input[1] == "set") settings.SetProfile(input[2], input[3], input[4]);
            else throw new ArgumentException("profiles list|add ID|use ID|set ID KEY VALUE --config PATH");
        }
        else
        {
            await using var runtime = RuntimeComposition.Create(settings.Load(), path, settings.ReadCatalog());
            if (input[0] == "operations") return await OperationCommands.RunAsync(input, runtime);
            if (input[0] == "capture") return await CaptureCommands.RunLocalAsync(runtime, input);
            if (input[0] == "transcribe")
            {
                if (input.Length < 2) throw new ArgumentException("transcribe FILE --config PATH [--profile ID --output FILE --keep-audio]");
                var options = CliOptions.Read(input, 2, ["--profile", "--output"], ["--keep-audio"]);
                var profileId = options.GetValueOrDefault("--profile", runtime.Configuration.ActiveProfile);
                if (!runtime.Configuration.Profiles.TryGetValue(profileId, out var profile)) throw new ArgumentException("Unknown profile.");
                var session = runtime.Sessions.Create(new(Path.GetFileName(input[1]),
                    [new("file", runtime.Configuration.FileSourceId, Path.GetFullPath(input[1]))], profile), options.ContainsKey("--keep-audio"));
                ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; _ = runtime.Sessions.CancelAsync(session.Id); };
                Console.CancelKeyPress += onCancel;
                try
                {
                    session.Start(); await runtime.Sessions.WaitForCompletionAsync(session.Id);
                    Console.Error.WriteLine($"Session {session.Id}: {session.Snapshot.State}; waiting for selected postprocessors.");
                    await runtime.Sessions.WaitForObserversAsync(session.Id);
                }
                finally { Console.CancelKeyPress -= onCancel; }
                var document = runtime.Sessions.GetTranscript(session.Id);
                if (options.TryGetValue("--output", out var output)) await TranscriptExport.WriteJsonAsync(document, output);
                else result = document;
                if (profile.Postprocessors?.Count > 0) Console.Error.WriteLine(JsonSerializer.Serialize(runtime.Postprocessing.States(session.Id), TranscriptExport.JsonOptions));
                if (result is not null) Console.WriteLine(JsonSerializer.Serialize(result, TranscriptExport.JsonOptions));
                return session.Snapshot.State switch { SessionState.Completed => 0, SessionState.Canceled => 130, _ => 1 };
            }
            if (input[0] == "analyze")
            {
                if (input.Length < 2) throw new ArgumentException("analyze SESSION_ID --config PATH [--goals-file FILE]");
                var options = CliOptions.Read(input, 2, ["--goals-file"]);
                var goals = options.TryGetValue("--goals-file", out var file) ? JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(file)) ?? [] : [];
                using var cancellation = new CancellationTokenSource();
                ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += cancel;
                try { result = await runtime.Services.GetRequiredService<MeetingAnalysisService>().AnalyzeAsync(Guid.Parse(input[1]), runtime.Configuration.ScopeId, goals, cancellation.Token); }
                catch (OperationCanceledException) { return 130; }
                finally { Console.CancelKeyPress -= cancel; }
            }
            else if (input[0] == "archive")
            {
                const string usage = "archive list|search QUERY|show ID|delete ID --config PATH";
                if (input.Length < 2) throw new ArgumentException(usage);
                if (input[1] == "show" && input.Length >= 3)
                {
                    var options = CliOptions.Read(input, 3, ["--format", "--output"]);
                    return await ArchiveCommands.ExportAsync(runtime.Archive.Get(Guid.Parse(input[2])), options, TranscriptExport.JsonOptions);
                }
                if (input.Length >= 3 && input[1] == "delete")
                {
                    var options = CliOptions.Read(input, 3, [], ["--confirm"]);
                    if (!options.ContainsKey("--confirm")) throw new SonatryException("confirmation_required", "Deleting a meeting requires --confirm.");
                    var id = Guid.Parse(input[2]);
                    await runtime.Archive.DeleteAsync(id);
                    result = new { deleted = id };
                }
                else result = input[1] switch
                {
                    "list" when input.Length == 2 => runtime.Archive.List(),
                    "search" when input.Length == 3 => runtime.Archive.Search(input[2]),
                    _ => throw new ArgumentException(usage)
                };
            }
            else if (input[0] == "analysis" && input.Length == 2) result = runtime.Services.GetRequiredService<MeetingAnalysisService>().Get(Guid.Parse(input[1]));
            else if (MeetingCommands.Handles(input[0])) result = await MeetingCommands.RunAsync(input, runtime);
            else if (input[0] == "panels") result = await PanelCommands.RunAsync(input, runtime);
            else if (input[0] == "agenda" && input.Length == 1) result = runtime.Services.GetRequiredService<MeetingAnalysisService>().Agenda(runtime.Configuration.ScopeId);
            else if (input[0] == "segments" && input.Length == 3)
                result = runtime.Artifacts.ListSessionArtifacts(Guid.Parse(input[1]), input[2], scopeId: runtime.Configuration.ScopeId);
            else if (input[0] != "analyze")
                result = await SessionQueryCommands.RunAsync(input, runtime.Queries.List(),
                    (id, sessionId) => runtime.Queries.ReadAsync(id, sessionId).AsTask());
        }
        Console.WriteLine(JsonSerializer.Serialize(result ?? new { saved = path }, TranscriptExport.JsonOptions));
        return 0;
    }
}
