using Sonatry.Composition;
using System.Text.Json;
using Sonatry.Configuration;
using Sonatry.Net.Host;

namespace Sonatry;

internal static class InterfaceCommands
{
    public static int Run(string[] arguments)
    {
        var configOption = Array.IndexOf(arguments, "--config");
        if (configOption <= 0 || configOption + 1 == arguments.Length ||
            Array.LastIndexOf(arguments, "--config") != configOption ||
            arguments[configOption + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Expected interfaces list|use ID...|enable ID...|disable ID... --config PATH.");

        var path = Path.GetFullPath(arguments[configOption + 1]);
        string[] ids = [..arguments[1..configOption], ..arguments[(configOption + 2)..]];
        var settings = RuntimeComposition.Configuration(path, typeof(Sonatry.Client.IClientInterfacePlugin).Assembly);
        var exists = File.Exists(path);
        var current = (exists ? InterfaceSettings.From(settings.Load()) : new InterfaceSettings()).Include(
            settings.ReadCatalog().Types.Values.Where(plugin => plugin.Definition.Roles.Any(role => role is "client" or "server"))
                .Select(plugin => plugin.Definition.Type));
        if (arguments[0] == "list" && ids.Length == 0)
        {
            Console.WriteLine(JsonSerializer.Serialize(current, ConfigurationStore.JsonOptions));
            return 0;
        }
        if (arguments[0] is not ("use" or "enable" or "disable") || ids.Length == 0)
            throw new ArgumentException("Choose list, use ID..., enable ID..., or disable ID....");

        var selected = arguments[0] == "use" ? current with { Enabled = current.Enabled.ToDictionary(pair => pair.Key, _ => false) } : current;
        foreach (var id in ids)
            selected = selected.SetEnabled(id, arguments[0] != "disable");

        if (exists) settings.SaveInterfaces(selected);
        else settings.Initialize(BuiltInPlugins.Defaults() with { Interfaces = selected });
        Console.WriteLine(JsonSerializer.Serialize(selected, ConfigurationStore.JsonOptions));
        return 0;
    }
}
