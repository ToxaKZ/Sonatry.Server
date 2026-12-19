using System.Text.Json;
using Sonatry.Api;
using Sonatry.Application;
using Sonatry.Client;
using Sonatry.Net.Host;

namespace Sonatry.Cli;

internal static class CaptureCommands
{
    private const string Usage = "capture list|permission SOURCE_ID|start SOURCE_ID DEVICE_ID [SOURCE_ID DEVICE_ID ...] [--profile ID --title TEXT --request-id ID]";

    public static async Task<object> RunConnectedAsync(SonatryClient client, string[] args)
    {
        if (args.Length == 2 && args[1] == "list") return await client.ListCaptureAsync();
        if (args.Length == 3 && args[1] == "permission") return await client.RequestCapturePermissionAsync(args[2]);
        var (selections, options) = ReadStart(args);
        return await client.StartCaptureAsync(new(selections, options.GetValueOrDefault("--request-id", Guid.NewGuid().ToString("N")),
            options.GetValueOrDefault("--profile"), options.GetValueOrDefault("--title")));
    }

    public static async Task<int> RunLocalAsync(HostRuntime runtime, string[] args)
    {
        if (args.Length == 2 && args[1] == "list") { Write(await runtime.Capture.ListAsync()); return 0; }
        if (args.Length == 3 && args[1] == "permission") { Write(await runtime.Capture.RequestPermissionAsync(args[2])); return 0; }
        var (selections, options) = ReadStart(args);
        if (options.ContainsKey("--request-id")) throw new ArgumentException("--request-id requires a connected host (--server URL).");
        var profileId = options.GetValueOrDefault("--profile", runtime.Configuration.ActiveProfile);
        if (!runtime.Configuration.Profiles.TryGetValue(profileId, out var profile)) throw new ArgumentException("Unknown profile: " + profileId);
        var session = await runtime.Capture.StartAsync(options.GetValueOrDefault("--title", "Audio capture"), selections, profile);
        var interrupts = 0;
        Task? stopping = null;
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            if (Interlocked.Increment(ref interrupts) == 1) stopping = runtime.Sessions.StopAsync(session.Id);
            else _ = runtime.Sessions.CancelAsync(session.Id);
        };
        Console.CancelKeyPress += cancel;
        Console.Error.WriteLine($"LOCAL SDK session {session.Id}. Ctrl+C finishes and transcribes the tail; press again to cancel.");
        try
        {
            await runtime.Sessions.WaitForCompletionAsync(session.Id);
            if (stopping is not null) await stopping;
            Write(runtime.Sessions.GetTranscript(session.Id));
            return session.Snapshot.State == SessionState.Completed ? 0 : session.Snapshot.State == SessionState.Canceled ? 130 : 1;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static (IReadOnlyList<AudioCaptureSelection> Selections, Dictionary<string, string> Options) ReadStart(string[] args)
    {
        if (args.Length < 4 || args[1] != "start") throw new ArgumentException(Usage);
        var optionStart = Array.FindIndex(args, 2, value => value.StartsWith("--", StringComparison.Ordinal));
        if (optionStart < 0) optionStart = args.Length;
        if ((optionStart - 2) % 2 != 0 || optionStart is < 4 or > 18) throw new ArgumentException(Usage);
        var selections = new List<AudioCaptureSelection>();
        for (var i = 2; i < optionStart; i += 2) selections.Add(new(args[i], args[i + 1], "track-" + (selections.Count + 1)));
        var options = CliOptions.Read(args, optionStart, ["--profile", "--title", "--request-id"]);
        return (selections, options);
    }

    private static void Write(object result) => Console.WriteLine(JsonSerializer.Serialize(result, ApiJson.Options));
}
