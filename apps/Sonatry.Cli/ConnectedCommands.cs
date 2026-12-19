using System.Text.Json;
using Sonatry.Api;
using Sonatry.Application;
using Sonatry.Client;
using Sonatry.Configuration;

namespace Sonatry.Cli;

internal static class ConnectedCommands
{
    public static async Task<int> RunAsync(string[] arguments)
    {
        var (connection, args) = ServerConnectionOptions.Parse(arguments);
        using var client = connection.CreateClient("cli");
        if (args.Length == 0) args = ["capabilities"];
        object? result;
        switch (args[0])
        {
            case "capabilities": result = await client.GetCapabilitiesAsync(); break;
            case "operations": return await OperationCommands.RunAsync(args, client);
            case "transcribe": return await TranscribeAsync(client, args);
            case "preview": return await PreviewCommands.RunAsync(args, client: client);
            case "sessions": result = await SessionsAsync(client, args); break;
            case "capture": result = await CaptureCommands.RunConnectedAsync(client, args); break;
            case "archive": return await ArchiveAsync(client, args);
            case "analyze":
                Require(args, 2, "analyze SESSION_ID [--goals-file FILE --request-id ID]");
                var analysisOptions = CliOptions.Read(args, 2, ["--goals-file", "--request-id"]);
                var goals = analysisOptions.TryGetValue("--goals-file", out var file)
                    ? JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(file)) ?? [] : [];
                result = await client.StartAnalysisAsync(new(Guid.Parse(args[1]), analysisOptions.GetValueOrDefault("--request-id", Guid.NewGuid().ToString("N")), goals));
                break;
            case "analysis": Require(args, 2, "analysis SESSION_ID"); result = await client.GetAnalysisAsync(Guid.Parse(args[1])); break;
            case "jobs": return await JobsAsync(client, args);
            case "events": return await EventsAsync(client, args);
            case "segments":
                Require(args, 3, "segments SESSION_ID PROCESSOR_ID [--offset N --limit N]");
                var segmentOptions = CliOptions.Read(args, 3, ["--offset", "--limit"]);
                result = await client.GetArtifactsAsync(Guid.Parse(args[1]), args[2], segmentOptions.Number("--offset", 0), segmentOptions.Number("--limit", 10)); break;
            case "panels": result = await PanelCommands.RunAsync(args, client); break;
            case "config": result = await ConfigurationAsync(client, args); break;
            case "plugins": result = await PluginsAsync(client, args); break;
            case "profiles": result = await ProfilesAsync(client, args); break;
            case "credentials": result = await CredentialsAsync(client, args); break;
            case var command when MeetingCommands.Handles(command):
                result = await MeetingCommands.RunAsync(args, client); break;
            case "agenda": result = await client.GetAgendaAsync(); break;
            default:
                IReadOnlyList<SessionQueryDefinition> queries;
                try { queries = await client.ListSessionQueriesAsync(); }
                catch (SonatryClientException error) when (error.StatusCode == 404) { queries = []; }
                result = await SessionQueryCommands.RunAsync(args, queries, (id, sessionId) => client.ReadSessionQueryAsync(id, sessionId));
                break;
        }
        Write(result); return 0;
    }

    private static async Task<int> TranscribeAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "transcribe FILE [--profile ID --output FILE.json --keep-audio]");
        var options = CliOptions.Read(args, 2, ["--profile", "--output"], ["--keep-audio"]);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        SessionSnapshot? session = null;
        try
        {
            session = await client.StartFileAsync(args[1], options.GetValueOrDefault("--profile"), keepAudio: options.ContainsKey("--keep-audio"), cancellationToken: cancellation.Token);
            Console.Error.WriteLine($"Host session: {session.Id}");
            while (!Terminal(session.State))
            {
                await Task.Delay(250, cancellation.Token);
                session = await client.GetSessionAsync(session.Id, cancellation.Token);
            }
            var document = await DocumentAsync(client, session.Id, cancellation.Token);
            if (options.TryGetValue("--output", out var path)) await TranscriptExport.WriteJsonAsync(document, path, cancellation.Token);
            else Write(document);
            if (session.Failure is { } failure) Console.Error.WriteLine(failure.Code + ": " + failure.Message);
            if (session.Profile.Postprocessors?.Count > 0) Console.Error.WriteLine(JsonSerializer.Serialize(await client.GetPostprocessingAsync(session.Id), ApiJson.Options));
            return session.State == SessionState.Completed ? 0 : session.State == SessionState.Canceled ? 130 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (session is not null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await client.CancelSessionAsync(session.Id, timeout.Token, confirmed: true); }
                catch (Exception error) { Console.Error.WriteLine($"Cancel could not be confirmed for {session.Id}: {error.Message}"); }
            }
            return 130;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static async Task<object> SessionsAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "sessions list|get ID|stop ID|cancel ID");
        if (args[1] == "list" && args.Length == 2) return await client.ListSessionsAsync();
        Require(args, 3, "sessions get ID|stop ID|cancel ID --confirm"); var id = Guid.Parse(args[2]);
        var options = CliOptions.Read(args, 3, [], args[1] == "cancel" ? ["--confirm"] : []);
        return args[1] switch
        {
            "get" => await client.GetSessionAsync(id), "stop" => await client.StopSessionAsync(id), "cancel" => await client.CancelSessionAsync(id, confirmed: options.ContainsKey("--confirm")),
            _ => throw new ArgumentException("sessions list|get ID|stop ID|cancel ID")
        };
    }
    private static async Task<int> ArchiveAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "archive list|search QUERY|show ID|delete ID");
        if (args[1] == "list")
        {
            var options = CliOptions.Read(args, 2, ["--offset", "--limit"]);
            Write(await client.ListArchiveAsync(options.Number("--offset", 0), options.Number("--limit", 50))); return 0;
        }
        Require(args, 3, "archive search QUERY|show ID|delete ID");
        if (args[1] == "search")
        {
            var options = CliOptions.Read(args, 3, ["--offset", "--limit"]);
            Write(await client.SearchAsync(args[2], options.Number("--offset", 0), options.Number("--limit", 50))); return 0;
        }
        if (args[1] == "delete")
        {
            var options = CliOptions.Read(args, 3, [], ["--confirm"]);
            Write(await client.DeleteMeetingAsync(Guid.Parse(args[2]), confirmed: options.ContainsKey("--confirm")));
            return 0;
        }
        if (args[1] != "show") throw new ArgumentException("Unknown archive command.");
        var export = CliOptions.Read(args, 3, ["--format", "--output"]);
        var document = await DocumentAsync(client, Guid.Parse(args[2]));
        return await ArchiveCommands.ExportAsync(document, export, ApiJson.Options);
    }
    private static async Task<int> JobsAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "jobs list|get ID|cancel ID|wait ID");
        if (args[1] == "list")
        {
            var options = CliOptions.Read(args, 2, ["--offset", "--limit"]);
            Write(await client.ListJobsAsync(options.Number("--offset", 0), options.Number("--limit", 50)));
            return 0;
        }
        Require(args, 3, "jobs get|cancel|wait ID"); var id = Guid.Parse(args[2]);
        if (args[1] == "cancel")
        {
            var options = CliOptions.Read(args, 3, [], ["--confirm"]);
            Write(await client.CancelJobAsync(id, confirmed: options.ContainsKey("--confirm")));
            return 0;
        }
        var job = await client.GetJobAsync(id);
        if (args[1] == "get") { Write(job); return 0; }
        if (args[1] != "wait") throw new ArgumentException("jobs get|cancel|wait ID");
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            while (job.Status is "queued" or "running" or "pending")
            { await Task.Delay(250, cancellation.Token); job = await client.GetJobAsync(id, cancellation.Token); }
            Write(job); return job.Status == "completed" ? 0 : job.Status == "canceled" ? 130 : 1;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }
    private static async Task<int> EventsAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "events SESSION_ID [--after N]"); var options = CliOptions.Read(args, 2, ["--after"]);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try { await foreach (var item in client.WatchSessionAsync(Guid.Parse(args[1]), options.Number("--after", 0), cancellation.Token)) Console.WriteLine(JsonSerializer.Serialize(item, ApiJson.Options)); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        finally { Console.CancelKeyPress -= cancel; }
        return 0;
    }
    private static async Task<object> ConfigurationAsync(SonatryClient client, string[] args)
    {
        const string usage = "config show|reload|set KEY VALUE|interface enable|disable ID";
        Require(args, 2, usage);
        if (args[1] == "show") return await client.GetConfigurationAsync();
        if (args[1] == "reload") return await client.ReloadAsync();
        if (args is ["config", "interface", "enable" or "disable", var id])
            return await client.MutateConfigurationAsync(new("enableInterface", Key: id, Enabled: args[2] == "enable"));
        if (args is ["config", "set", var key, var value, ..])
            return await client.MutateConfigurationAsync(new("setHost", Key: key, Value: value));
        throw new ArgumentException(usage);
    }
    private static async Task<object> PluginsAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "plugins list|types|add ID TYPE|set ID KEY VALUE|enable ID|disable ID|remove ID");
        if (args[1] is "list" or "types")
        {
            var config = await client.GetConfigurationAsync();
            return args[1] == "types" ? (object)config.PluginTypes : config.Configuration.Plugins;
        }
        var mutation = args[1] switch
        {
            "add" when args.Length == 4 => new ConfigurationMutation("addPlugin", args[2], Type: args[3]),
            "set" when args.Length == 5 => new("setPlugin", args[2], args[3], args[4]),
            "enable" or "disable" when args.Length == 3 => new("enablePlugin", args[2], Enabled: args[1] == "enable"),
            "remove" when args.Length == 3 => new("removePlugin", args[2]),
            _ => throw new ArgumentException("Invalid plugin command arguments.")
        };
        return await client.MutateConfigurationAsync(mutation);
    }
    private static async Task<object> ProfilesAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "profiles list|add ID|use ID|set ID KEY VALUE");
        if (args[1] == "list") return (await client.GetConfigurationAsync()).Configuration.Profiles;
        var mutation = args[1] switch
        {
            "add" when args.Length == 3 => new ConfigurationMutation("addProfile", args[2]),
            "use" when args.Length == 3 => new("setHost", Key: "activeProfile", Value: args[2]),
            "set" when args.Length == 5 => new("setProfile", args[2], args[3], args[4]),
            _ => throw new ArgumentException("Invalid profile command arguments.")
        };
        return await client.MutateConfigurationAsync(mutation);
    }
    private static async Task<object> CredentialsAsync(SonatryClient client, string[] args)
    {
        Require(args, 2, "credentials list|set NAME|remove NAME");
        var names = await client.ListCredentialsAsync();
        if (args[1] == "list") return names;
        Require(args, 3, "credentials set NAME|remove NAME");
        if (args[1] == "remove")
        {
            var options = CliOptions.Read(args, 3, [], ["--confirm"]);
            return await client.RemoveCredentialAsync(args[2], confirmed: options.ContainsKey("--confirm"));
        }
        if (args[1] != "set") throw new ArgumentException("credentials list|set NAME|remove NAME");
        var value = await SecretPrompt.ReadAsync("Ключ (ввод скрыт): ");
        return await client.SetCredentialAsync(args[2], value);
    }
    private static async Task<TranscriptDocument> DocumentAsync(SonatryClient client, Guid id, CancellationToken token = default)
    {
        var segments = new List<TranscriptSegment>(); var page = await client.GetTranscriptAsync(id, token: token);
        var session = page.Session;
        while (true)
        {
            segments.AddRange(page.Segments);
            if (page.NextOffset is not { } offset) return new(1, session, segments);
            page = await client.GetTranscriptAsync(id, offset, token: token);
        }
    }
    private static bool Terminal(SessionState state) => state is SessionState.Completed or SessionState.Canceled or SessionState.Failed or SessionState.Interrupted;
    private static void Require(string[] args, int count, string usage) { if (args.Length < count) throw new ArgumentException(usage); }
    private static void Write(object? value) => Console.WriteLine(JsonSerializer.Serialize(value, ApiJson.Options));
}
