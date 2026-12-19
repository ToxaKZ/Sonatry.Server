using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Notes;
using Xunit;

namespace Sonatry.Tests;

public sealed class PluginBundleChangeTests
{
    [Fact]
    public void AChangedEntryCannotBeLoadedFromAnOlderCatalogSnapshot()
    {
        using var directory = new TemporaryDirectory();
        var (loader, configuration, folder) = Bundle(directory.Path);
        var catalog = loader.Read();
        var entry = Path.Combine(folder, Path.GetFileName(typeof(ExternalNotesObserverPlugin).Assembly.Location));
        AppendByte(entry);
        var error = Assert.Throws<SonatryException>(() => catalog.RegisterAll(new ServiceCollection(), configuration, directory.Path));
        Assert.Equal("plugin_restart_required", error.Code);
    }

    [Fact]
    public void AChangedDependencyRequiresRestartWithAnUnchangedManifest()
    {
        using var directory = new TemporaryDirectory();
        var (loader, configuration, folder) = Bundle(directory.Path);
        loader.Read().RegisterAll(new ServiceCollection(), configuration, directory.Path);
        Assert.Empty(loader.Read().Issues);
        var manifest = File.ReadAllBytes(Path.Combine(folder, PluginManifest.FileName));
        AppendByte(Path.Combine(folder, Path.GetFileName(typeof(IMeetingAnalysisObserver).Assembly.Location)));
        var updated = loader.Read();
        Assert.Single(updated.Issues);
        Assert.Contains("Перезапустите", updated.Issues[0]);
        Assert.DoesNotContain("external-notes-observer", updated.Types.Keys);
        Assert.Equal(manifest, File.ReadAllBytes(Path.Combine(folder, PluginManifest.FileName)));
    }

    private static (PluginDirectory Loader, HostConfiguration Configuration, string Folder) Bundle(string root)
    {
        var entry = typeof(ExternalNotesObserverPlugin).Assembly.Location;
        var plugin = new ExternalNotesObserverPlugin();
        var manifest = new PluginManifest("1.0.0", PluginManifest.CurrentApiVersion, Path.GetFileName(entry), typeof(ExternalNotesObserverPlugin).FullName!, plugin.Definition);
        var folder = Path.Combine(root, "plugins", "observer");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), JsonSerializer.Serialize(manifest, ConfigurationStore.JsonOptions));
        foreach (var file in new[] { entry, Path.ChangeExtension(entry, ".deps.json"), typeof(IMeetingAnalysisObserver).Assembly.Location })
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        var configuration = new HostConfiguration(1,
            new() { ["observer"] = new(manifest.Definition.Type, true, new()) }, new() { ["local"] = new() });
        var loader = new PluginDirectory(Path.Combine(root, "host.json"), installed: null, [typeof(IMeetingAnalysisObserver).Assembly]);
        return (loader, configuration, folder);
    }

    private static void AppendByte(string path)
    {
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write);
        stream.WriteByte(0);
    }
}
