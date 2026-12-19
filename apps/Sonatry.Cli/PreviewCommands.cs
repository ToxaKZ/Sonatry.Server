using System.Globalization;
using System.Text.Json;
using Sonatry.Application;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;

namespace Sonatry.Cli;

internal static class PreviewCommands
{
    public const string Usage = "preview FILE [--draft CONFIG.json --profile ID --start SECONDS --duration SECONDS --output RESULT.json]";
    public const string SaveUsage = "preview save RESULT.json --config PATH [--server URL]";

    public static async Task<int> RunAsync(string[] args, ConfigurationService? settings = null, SonatryClient? client = null)
    {
        if (args.Length < 2) throw new ArgumentException(Usage);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            if (args[1] == "save")
            {
                if (args.Length != 3) throw new ArgumentException(SaveUsage);
                var result = await ReadResultAsync(args[2], cancellation.Token);
                if (client is not null)
                    Write(await client.SavePreviewAsync(result, cancellation.Token));
                else
                {
                    settings!.SavePreview(result);
                    Write(new { saved = result.Id });
                }
                return 0;
            }

            var values = CliOptions.Read(args, 2, ["--draft", "--profile", "--start", "--duration", "--output"]);
            var start = Seconds(values, "--start", 0);
            var duration = Seconds(values, "--duration", 15);
            if (start < 0 || duration <= 0 || duration > RecognitionPreviewOptions.MaximumDurationSeconds)
                throw new ArgumentException("Preview start must be nonnegative and duration must be greater than zero and at most 120 seconds.");

            HostConfiguration baseline;
            string revision;
            if (client is not null)
            {
                var snapshot = await client.GetConfigurationAsync(cancellation.Token);
                baseline = snapshot.Configuration;
                revision = snapshot.Revision ?? ConfigurationStore.Revision(baseline);
            }
            else
            {
                baseline = settings!.Load();
                revision = ConfigurationStore.Revision(baseline);
            }
            var draft = values.TryGetValue("--draft", out var draftPath)
                ? ConfigurationStore.Load(draftPath) : ConfigurationStore.Snapshot(baseline);
            var options = new RecognitionPreviewOptions(draft, values.GetValueOrDefault("--profile", draft.ActiveProfile), start, duration, revision);
            RecognitionPreviewResult preview;
            if (client is not null)
                preview = await client.PreviewAsync(args[1], options, cancellation.Token);
            else
            {
                var service = new RecognitionPreviewService(settings!.Path, settings.ReadCatalog);
                preview = await service.RunAsync(args[1], options, cancellation.Token);
            }

            if (values.TryGetValue("--output", out var output))
                await WriteResultAsync(preview, output, cancellation.Token);
            else Write(preview);
            if (preview.Transcript.Session.Failure is { } failure)
                Console.Error.WriteLine(failure.Code + ": " + failure.Message);
            return preview.Transcript.Session.State == SessionState.Completed ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static double Seconds(Dictionary<string, string> values, string key, double fallback)
    {
        if (!values.TryGetValue(key, out var text)) return fallback;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || !double.IsFinite(seconds))
            throw new ArgumentException(key + " must be a finite number of seconds.");
        return seconds;
    }

    private static async Task<RecognitionPreviewResult> ReadResultAsync(string path, CancellationToken token)
    {
        if (new FileInfo(path).Length > 4194304) throw new ArgumentException("Preview result exceeds 4 MiB.");
        var result = JsonSerializer.Deserialize<RecognitionPreviewResult>(await File.ReadAllTextAsync(path, token), TranscriptExport.JsonOptions);
        return result ?? throw new ArgumentException("Preview result is empty.");
    }

    private static async Task WriteResultAsync(RecognitionPreviewResult result, string path, CancellationToken token)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(result, TranscriptExport.JsonOptions) + Environment.NewLine, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Write(object result) => Console.WriteLine(JsonSerializer.Serialize(result, TranscriptExport.JsonOptions));
}
