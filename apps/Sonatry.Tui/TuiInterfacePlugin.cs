using System.Text;
using System.Text.Json;
using Sonatry.Client;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Api;
using Sonatry.Composition;

namespace Sonatry.Tui;

public sealed class TuiInterfacePlugin : IClientInterfacePlugin
{
    public string Id => "tui";

    public async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            ITuiBackend backend;
            string? configurationPath;
            bool check;
            if (args.Contains("--server"))
            {
                var (connection, remaining) = ServerConnectionOptions.Parse(args);
                if (remaining.Any(argument => argument != "--check")) throw new ArgumentException("Unknown connected TUI option.");
                backend = new RemoteTuiBackend(connection.CreateClient(Id), connection.Server);
                configurationPath = connection.ConfigurationPath;
                check = remaining.Contains("--check");
            }
            else
            {
                if (args.Length < 2 || args[0] != "--config")
                {
                    Console.WriteLine("Connected TUI: --server URL [--config PATH | --token-env NAME] [--check]\nEmbedded SDK mode: --config PATH [--check]");
                    return 2;
                }
                var path = Path.GetFullPath(args[1]);
                var settings = RuntimeComposition.Configuration(path, typeof(ITuiPlugin).Assembly, typeof(IClientInterfacePlugin).Assembly,
                    typeof(Terminal.Gui.ViewBase.View).Assembly);
                if (!File.Exists(settings.Path)) settings.Initialize(BuiltInPlugins.Defaults());
                InterfaceSettings.From(settings.Load()).Require(Id);
                backend = new LocalTuiBackend(settings);
                configurationPath = settings.Path;
                check = args.Contains("--check");
            }
            await using (backend)
            {
                var capabilities = await ReadCapabilitiesAsync(backend);
                if (check)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { mode = backend.IsEmbedded ? "embedded-sdk" : "connected",
                        connection = backend.ConnectionLabel, capabilities }, ConfigurationStore.JsonOptions));
                    return 0;
                }
                if (Console.IsInputRedirected || Console.IsOutputRedirected)
                { Console.Error.WriteLine("TUI requires an interactive terminal. Use CLI or --check for scripts."); return 2; }
                var preferencesPath = configurationPath is not null
                    ? configurationPath + ".tui.json"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sonatry", "tui-modules.json");
                var preferences = new TuiModulePreferences(preferencesPath);
                var savedModules = preferences.Load();
                var modules = new TuiPluginRegistry(preferences.Save);
                void Register(ITuiPlugin module, bool enabledByDefault = true)
                    => modules.Register(module, savedModules.GetValueOrDefault(module.Id, enabledByDefault));
                Register(new TuiNotesPlugin());
                Register(new TuiAnalysisPlugin());
                Register(new TuiTranslationPlugin());
                Register(new TuiFollowUpPlugin());
                Register(new TuiRecognitionPreviewPlugin());
                Register(new TuiOperationsPlugin());
                Register(new TuiWorkspacePanelsPlugin());
                Register(new TuiAudioPanelsPlugin(), enabledByDefault: false);
                if (configurationPath is not null)
                    foreach (var package in RuntimeComposition.Configuration(configurationPath, typeof(ITuiPlugin).Assembly,
                        typeof(IClientInterfacePlugin).Assembly, typeof(Terminal.Gui.ViewBase.View).Assembly).ReadCatalog().Types.Values
                        .Where(package => package.Definition.Roles.Contains("tui", StringComparer.Ordinal)))
                        Register(package.GetCapability<ITuiPlugin>() ?? throw new SonatryException("invalid_tui_plugin", "The package does not provide ITuiPlugin."));
                using var app = Terminal.Gui.App.Application.Create().Init();
                var context = new TuiHostContext(backend, modules, capabilities) { TrackLabel = track => TuiNames.Track(track.Id) };
                using var shell = new TuiShell(context);
                app.Run(shell);
            }
            return 0;
        }
        catch (OperationCanceledException) { return 130; }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }

    private async Task<HostCapabilities> ReadCapabilitiesAsync(ITuiBackend backend)
    {
        try
        {
            var capabilities = await backend.CapabilitiesAsync();
            capabilities.Interfaces?.Require(Id);
            return capabilities;
        }
        catch (SonatryClientException error) when (error.StatusCode == 404)
        {
            throw new SonatryException("interface_unavailable", "Сервер Sonatry не предоставляет транспорт для TUI. Проверьте адрес и настройки интерфейсов.", error);
        }
    }
}
