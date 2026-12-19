using Sonatry;
using Sonatry.Cli;
using Sonatry.Client;
using Sonatry.Tui;
using Sonatry.Composition;
using Sonatry.Configuration;
using System.Text.Json;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine("sonatry interfaces list|use ID...|enable ID...|disable ID... --config PATH");
    Console.WriteLine("sonatry tui --config PATH [--server URL]");
    Console.WriteLine("sonatry cli COMMAND [--config PATH] [--server URL]");
    return 0;
}

try
{
    var arguments = args[1..];
    if (args[0] == "interfaces") return InterfaceCommands.Run(arguments);

    var configIndex = Array.IndexOf(arguments, "--config");
    var settings = configIndex >= 0 && configIndex + 1 < arguments.Length
        ? RuntimeComposition.Configuration(Path.GetFullPath(arguments[configIndex + 1]), typeof(IClientInterfacePlugin).Assembly) : null;
    var packages = settings?.ReadCatalog() ?? new PluginCatalog([]);
    var catalog = new InterfacePluginCatalog<IClientInterfacePlugin>([new CliInterfacePlugin(), new TuiInterfacePlugin()], packages, "client");
    var plugin = catalog.Get(args[0]);
    if (!arguments.Contains("--server"))
        (settings is not null && File.Exists(settings.Path) ? InterfaceSettings.From(settings.Load()) : new InterfaceSettings()).Require(plugin.Id);
    return await plugin.RunAsync(arguments);
}
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or JsonException or SonatryException)
{
    Console.Error.WriteLine(error.Message);
    return error is ArgumentException ? 2 : 1;
}
