using System.Text;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;

namespace Sonatry.Cli;

internal static class OperationCommands
{
    public const string Usage = "operations list|describe ID|invoke ID [--input FILE|- --confirm --output FILE]|import FILE|download ID --output FILE";
    private const int MaximumInputBytes = 1048576;

    public static async Task<int> RunAsync(string[] args, SonatryClient client)
    {
        if (args.Length > 1 && args[1] is "import" or "download") return await TransferAsync(args, client);
        return await RunAsync(args, client.ListOperationsAsync, client.DescribeOperationAsync, client.InvokeOperationAsync);
    }

    public static Task<int> RunAsync(string[] args, HostRuntime runtime)
    {
        if (args.Length > 1 && args[1] is "import" or "download")
            throw new SonatryException("unsupported", "Managed import/download requires --server. Embedded applications use their own file streams.");
        return RunAsync(args,
            token => { token.ThrowIfCancellationRequested(); return Task.FromResult(runtime.Operations.List(["read", "control", "configure"])); },
            (id, token) =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(runtime.Operations.List(["read", "control", "configure"]).FirstOrDefault(item => item.Id == id)
                    ?? throw new SonatryException("not_found", "Operation not found: " + id));
            },
            (id, invocation, token) => runtime.Operations.InvokeAsync(id, invocation,
                new OperationContext(["read", "control", "configure"], invocation.Confirmed, runtime.Services), token).AsTask());
    }

    private static async Task<int> RunAsync(string[] args,
        Func<CancellationToken, Task<IReadOnlyList<OperationDefinition>>> list,
        Func<string, CancellationToken, Task<OperationDefinition>> describe,
        Func<string, OperationInvocation, CancellationToken, Task<JsonElement>> invoke)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            if (args is ["operations", "list"])
            {
                Write(await list(cancellation.Token));
                return 0;
            }
            if (args is ["operations", "describe", var described])
            {
                Write(await describe(described, cancellation.Token));
                return 0;
            }
            if (args.Length < 3 || args[1] != "invoke") throw new ArgumentException(Usage);
            var options = CliOptions.Read(args, 3, ["--input", "--output"], ["--confirm"]);
            var definition = await describe(args[2], cancellation.Token);
            if (definition.RequiresConfirmation && !options.ContainsKey("--confirm"))
                throw new SonatryException("confirmation_required", "This operation requires --confirm: " + definition.Id);
            var input = options.TryGetValue("--input", out var source)
                ? await ReadInputAsync(source, definition.SensitiveInput, cancellation.Token) : JsonSerializer.SerializeToElement(new { });
            var result = await invoke(definition.Id, new(input, options.ContainsKey("--confirm")), cancellation.Token);
            var text = definition.SensitiveInput ? "{\"completed\":true}" : JsonSerializer.Serialize(result, new JsonSerializerOptions(ApiJson.Options) { WriteIndented = true });
            if (options.TryGetValue("--output", out var path)) await WriteOutputAsync(path, text, cancellation.Token);
            else Console.WriteLine(text);
            return 0;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static async Task<int> TransferAsync(string[] args, SonatryClient client)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            if (args is ["operations", "import", var path])
            {
                Write(await client.ImportWavAsync(path, cancellation.Token));
                return 0;
            }
            if (args.Length >= 3 && args[1] == "download")
            {
                var options = CliOptions.Read(args, 3, ["--output"]);
                if (!options.TryGetValue("--output", out var output)) throw new ArgumentException(Usage);
                await client.DownloadAsync(Guid.Parse(args[2]), output, cancellation.Token);
                Write(new { saved = Path.GetFullPath(output) });
                return 0;
            }
            throw new ArgumentException(Usage);
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static async Task<JsonElement> ReadInputAsync(string source, bool sensitive, CancellationToken token)
    {
        if (source == "-" && sensitive && !Console.IsInputRedirected)
        {
            var hidden = await SecretPrompt.ReadAsync("Параметры JSON (ввод скрыт): ");
            using var secretDocument = JsonDocument.Parse(hidden);
            return secretDocument.RootElement.Clone();
        }
        using var file = source == "-" ? null : new StreamReader(File.OpenRead(source));
        var reader = file ?? Console.In;
        var input = new StringBuilder();
        var block = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(block.AsMemory(), token)) != 0)
        {
            if (input.Length + read > MaximumInputBytes) throw new ArgumentException("Operation input exceeds 1 MiB.");
            input.Append(block, 0, read);
        }
        var text = input.ToString();
        if (Encoding.UTF8.GetByteCount(text) > MaximumInputBytes) throw new ArgumentException("Operation input exceeds 1 MiB.");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static async Task WriteOutputAsync(string path, string text, CancellationToken token)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text + Environment.NewLine, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Write(object value) => Console.WriteLine(JsonSerializer.Serialize(value, ApiJson.Options));
}
