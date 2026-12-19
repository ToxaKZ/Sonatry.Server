using Sonatry.Composition;
using System.Diagnostics;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;

namespace Sonatry.Server.Verification;

public sealed class VerificationHost : IAsyncDisposable
{
    private Process? process;
    private readonly string executable;
    private Task? output;
    private Task? errors;
    private int starts;
    public string DirectoryPath { get; }
    public string ConfigurationPath { get; }
    public Uri Address { get; } = new(Environment.GetEnvironmentVariable("SONATRY_VERIFY_URL") ?? "http://127.0.0.1:18865");
    public string OwnerToken => CredentialService.ForConfiguration(ConfigurationPath).Store.Get("sonatry-host-owner")!;
    public string ReadToken => CredentialService.ForConfiguration(ConfigurationPath).Store.Get("sonatry-host-read")!;
    public SonatryClient Owner => new(Address, OwnerToken);
    public SonatryClient Reader => new(Address, ReadToken);
    public VerificationHost(string workspace)
    {
        DirectoryPath = Path.Combine(workspace, ".local", "server-verification", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        ConfigurationPath = Path.Combine(DirectoryPath, "config.json");
        var config = BuiltInPlugins.Defaults();
        config.Plugins["whisper"].Settings["modelPath"] = Path.Combine(workspace, ".local", "models", "ggml-base.bin");
        config.Plugins["sqlite"].Settings["databasePath"] = "meetings.db";
        config.Plugins["llm-meeting"].Settings["allowRemote"] = "false";
        config.Plugins["llm-meeting"].Settings["credentialName"] = "verification-nonexistent";
        config.Plugins["llm-meeting"].Settings["apiKeyEnv"] = "";
        var helper = Path.Combine(workspace, ".local", "native", "Sonatry Capture.app", "Contents", "MacOS", "Sonatry.Capture.MacOS");
        if (File.Exists(helper))
            foreach (var id in new[] { "macos-microphone", "macos-system" }) config.Plugins[id].Settings["helperPath"] = helper;
        ConfigurationStore.Save(ConfigurationPath, config with { ScopeId = "server-verification", Interfaces = new(Mcp: true, Http: true) });
        executable = Environment.GetEnvironmentVariable("SONATRY_SERVER_DLL") ?? Path.Combine(AppContext.BaseDirectory, "Sonatry.Server.dll");
        if (!File.Exists(executable)) throw new FileNotFoundException("Build or provide SONATRY_SERVER_DLL before running verification.", executable);
    }
    public async Task StartAsync(bool control = false)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in new[] { executable, "--config", ConfigurationPath, "--urls", Address.ToString() }) start.ArgumentList.Add(argument);
        if (control) start.ArgumentList.Add("--mcp-control");
        process = Process.Start(start) ?? throw new IOException("Server process could not start.");
        var log = Path.Combine(DirectoryPath, $"host-{++starts}");
        output = CopyLogAsync(process.StandardOutput, log + ".stdout.log");
        errors = CopyLogAsync(process.StandardError, log + ".stderr.log");
        using var probe = new HttpClient();
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (process.HasExited) throw new IOException("Server exited. See " + log + ".stderr.log");
            try { using var result = await probe.GetAsync(new Uri(Address, "api/v1/capabilities")); if ((int)result.StatusCode == 401) return; }
            catch (HttpRequestException) { }
            await Task.Delay(50);
        }
        throw new TimeoutException("Server did not listen in ten seconds.");
    }
    public async Task StopAsync()
    {
        if (process is null) return;
        if (!process.HasExited)
        {
            if (OperatingSystem.IsWindows()) process.Kill(entireProcessTree: true);
            else
            {
                var start = new ProcessStartInfo("kill") { UseShellExecute = false };
                start.ArgumentList.Add("-TERM"); start.ArgumentList.Add(process.Id.ToString());
                using var signal = Process.Start(start)!; await signal.WaitForExitAsync();
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
        if (output is not null) await output;
        if (errors is not null) await errors;
        process.Dispose(); process = null;
    }
    private static async Task CopyLogAsync(StreamReader input, string path)
    {
        await using var log = new StreamWriter(path);
        while (await input.ReadLineAsync() is { } line) await log.WriteLineAsync(line);
    }
    public async ValueTask DisposeAsync() => await StopAsync();
}
