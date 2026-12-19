using ModelContextProtocol;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Client;

namespace Sonatry.Server.Verification;

public static class BoundaryChecks
{
    public static async Task RunAsync(VerificationHost host, Action<bool, string> check)
    {
        await CapabilitiesPermissionChecks.RunAsync(host.DirectoryPath, check);
        var track = new TrackInput("file", "wav", "test.wav");
        var trackRoundTrip = JsonSerializer.Deserialize<TrackInput>(JsonSerializer.Serialize(track, ApiJson.Options), ApiJson.Options)!;
        var oldTrack = JsonSerializer.Deserialize<TrackInput>("{\"id\":\"file\",\"sourceId\":\"wav\",\"location\":\"test.wav\"}", ApiJson.Options)!;
        check(trackRoundTrip == track && oldTrack.Offset == TimeSpan.Zero, "TrackInput default constructor and JSON roundtrip preserve zero offset");
        var source = new SourceReference(Guid.NewGuid(), 1);
        var noTimes = new SegmentProcessingResult("text", "en", "context", source, []);
        var endOnly = new SegmentProcessingResult("text", "en", "context", source, [], End: TimeSpan.FromSeconds(2));
        var resultRoundTrip = JsonSerializer.Deserialize<SegmentProcessingResult>(JsonSerializer.Serialize(endOnly, ApiJson.Options), ApiJson.Options)!;
        check(noTimes.Start == TimeSpan.Zero && noTimes.End == TimeSpan.Zero && resultRoundTrip.Start == TimeSpan.Zero && resultRoundTrip.End == TimeSpan.FromSeconds(2), "segment-processing default and named-time constructors remain compatible with JSON");
        try { ServerOptions.Parse(["--config", host.ConfigurationPath, "--urls", "http://0.0.0.0:18865"]); throw new InvalidOperationException("Public bind was accepted."); }
        catch (ArgumentException) { check(true, "server refuses a non-loopback binding"); }
        try { McpResults.Read(() => new string('x', 65536)); throw new InvalidOperationException("Unbounded MCP response was accepted."); }
        catch (McpException error) when (error.Message.StartsWith("response_limit", StringComparison.Ordinal)) { check(true, "MCP responses are capped at 64 KiB"); }
        var directory = Path.Combine(host.DirectoryPath, "boundary"); Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, "existing.wav"); await File.WriteAllTextAsync(output, "previous recording");
        using (var http = new HttpClient(new InterruptedDownloadHandler()))
        using (var client = new SonatryClient(http, host.Address, "fake-local-verification-token"))
        {
            try { await client.DownloadAudioAsync(Guid.NewGuid(), "file", output); throw new InvalidOperationException("Interrupted download was accepted."); }
            catch (Exception error) when (error is IOException or HttpRequestException) { }
        }
        check(await File.ReadAllTextAsync(output) == "previous recording" && !Directory.EnumerateFiles(directory, "*.tmp").Any(), "interrupted audio download preserves existing output and removes temporary bytes");
        var options = new ServerOptions(Path.Combine(directory, "config.json"), host.Address.ToString(), Path.Combine(directory, "access.json"), false);
        var imports = new ManagedImports(options);
        try { await imports.SaveAsync(new MemoryStream(new byte[44]), "bad.wav", 44, default); throw new InvalidOperationException("Invalid WAV signature was accepted."); }
        catch (ServerException error) when (error.Code == "invalid_audio") { check(true, "managed import rejects an invalid WAV signature"); }
        try { await imports.SaveAsync(Stream.Null, "large.wav", ManagedImports.MaximumBytes + 1L, default); throw new InvalidOperationException("Oversized import was accepted."); }
        catch (ServerException error) when (error.StatusCode == 413) { check(true, "managed import enforces the 100 MiB size limit before reading"); }
        if (!OperatingSystem.IsWindows())
        {
            var id = Guid.NewGuid(); var target = Path.Combine(directory, "outside.wav");
            await File.WriteAllBytesAsync(target, new byte[44]);
            File.CreateSymbolicLink(Path.Combine(directory, "imports", id.ToString("N") + ".wav"), target);
            try { imports.Resolve(id); throw new InvalidOperationException("Import symlink was accepted."); }
            catch (ServerException error) when (error.Code == "unsafe_import_path") { check(true, "managed import refuses a symbolic-link escape"); }
        }
    }
}
