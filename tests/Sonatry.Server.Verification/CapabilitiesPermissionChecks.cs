using System.Text.Json;
using Sonatry.Api;
using Sonatry.Composition;

namespace Sonatry.Server.Verification;

public static class CapabilitiesPermissionChecks
{
    public static async Task RunAsync(string directory, Action<bool, string> check)
    {
        var path = Path.Combine(directory, "capabilities-permissions", "config.json");
        var options = new ServerOptions(path, "http://127.0.0.1:18865", Path.Combine(Path.GetDirectoryName(path)!, "access.json"), false);
        var settings = RuntimeComposition.Configuration(path);
        settings.Initialize(BuiltInPlugins.Defaults());
        await using var workspace = new ServerWorkspace(options, settings,
            configuration => RuntimeComposition.Create(configuration, path, settings.ReadCatalog()));
        await using var jobs = new AnalysisJobs(options);
        var operations = new ServerOperations(workspace, new ManagedImports(options), new CommandLedger(options), jobs);
        var reader = operations.Capabilities(new("owner", ["read"]));
        var owner = operations.Capabilities(new("read-only", ["read", "control", "configure"]));
        check(reader.Permissions!.SequenceEqual(["read"]) && owner.Permissions!.SequenceEqual(["read", "control", "configure"]),
            "capabilities reports actual actor permissions independently of the identity name");
        var roundTrip = JsonSerializer.Deserialize<HostCapabilities>(JsonSerializer.Serialize(owner, ApiJson.Options), ApiJson.Options)!;
        check(roundTrip.Permissions!.SequenceEqual(owner.Permissions!), "capabilities permissions survive the shared JSON roundtrip");
        var legacy = JsonSerializer.SerializeToNode(owner, ApiJson.Options)!;
        legacy.AsObject().Remove("permissions");
        check(JsonSerializer.Deserialize<HostCapabilities>(legacy, ApiJson.Options)!.Permissions is null,
            "capabilities from older hosts preserve unknown permissions as null");
        try { operations.Capabilities(new("owner", ["control"])); throw new InvalidOperationException("Capability read without permission was accepted."); }
        catch (SonatryException error) when (error.Code == "forbidden" && ServerErrors.Map(error, "verification").Status == 403) { check(true, "capability permission hints do not bypass server read authorization"); }
    }
}
