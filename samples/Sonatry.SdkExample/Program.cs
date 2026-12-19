using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry;
using Sonatry.Application;
using Sonatry.Core;
using Sonatry.Net;

if (args.Length < 3) { Console.Error.WriteLine("SDK example: MODEL EN.wav RU.wav [cancel]"); return 2; }
var services = new ServiceCollection();
services.AddSonatryCore();
services.AddSingleton(new NativeCoreConfiguration(new EngineConfiguration(new Dictionary<string, CorePlugin>
{
    ["wav"] = new("wav", new()), ["fixed"] = new("fixed", new()),
    ["whisper"] = new("whisper", new() { ["modelPath"] = Path.GetFullPath(args[0]) })
})));
services.AddSingleton<SessionService>();
await using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<SessionService>();
var first = client.Create(new("English", [new("en-file", "wav", args[1])], new(Language: "en")));
var second = client.Create(new("Russian", [new("ru-file", "wav", args[2])], new(Language: "ru")));
var timer = Stopwatch.StartNew();
first.Start();
second.Start();
long? cancelMs = null;
if (args.Length > 3 && args[3] == "cancel")
{
    await Task.Delay(100);
    var cancel = Stopwatch.StartNew();
    await first.CancelAsync();
    cancelMs = cancel.ElapsedMilliseconds;
}
await Task.WhenAll(first.Completion, second.Completion);
Console.WriteLine(JsonSerializer.Serialize(new
{
    elapsedMs = timer.ElapsedMilliseconds,
    workingSetBytes = Process.GetCurrentProcess().WorkingSet64,
    cancelMs,
    sessions = new[] { client.GetTranscript(first.Id), client.GetTranscript(second.Id) }
}, TranscriptExport.JsonOptions));
return second.Snapshot.State == SessionState.Completed && first.Snapshot.State ==
    (cancelMs.HasValue ? SessionState.Canceled : SessionState.Completed) ? 0 : 1;
