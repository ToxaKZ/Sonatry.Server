using Microsoft.Extensions.DependencyInjection;
using Sonatry.Asr.Whisper;
using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class WhisperConfigurationTests
{
    [Fact]
    public void WhisperModuleOwnsItsMetadataAndHasNoHostOrUiDependency()
    {
        var definition = WhisperPluginDefinition.Definition;
        Assert.Same(definition, BuiltInPlugins.Catalog.Types["whisper"].Definition);
        Assert.Equal(new[] { "modelPath", "threads", "useGpu" }, definition.Parameters.Select(parameter => parameter.Key));
        Assert.Equal("file", definition.Parameters.Single(parameter => parameter.Key == "modelPath").Kind);
        var threads = definition.Parameters.Single(parameter => parameter.Key == "threads");
        Assert.Equal("4", threads.Default);
        Assert.Equal(1, threads.Minimum);
        Assert.Equal(32, threads.Maximum);
        Assert.Equal("false", definition.Parameters.Single(parameter => parameter.Key == "useGpu").Default);
        Assert.All(definition.Parameters, parameter => Assert.False(string.IsNullOrWhiteSpace(parameter.Help)));
        Assert.DoesNotContain(definition.Parameters, parameter => parameter.Key is "language" or "chunkSeconds");
        Assert.DoesNotContain(typeof(WhisperPluginDefinition).Assembly.GetReferencedAssemblies(), assembly =>
            assembly.Name is "Sonatry.Core" or "Sonatry.Net.Host" or "Sonatry.Composition" or "Sonatry.Tui" or "Sonatry.Terminal");
    }

    [Fact]
    public void OptionsKeepDefaultsAndResolveTheConfiguredModelPath()
    {
        var defaults = new WhisperOptions("not-downloaded.bin");
        defaults.Validate();
        Assert.Equal(4, defaults.Threads);
        Assert.False(defaults.UseGpu);
        var options = WhisperOptions.FromSettings(new Dictionary<string, string> { ["modelPath"] = "models/custom.bin" },
            path => Path.GetFullPath(path, Path.GetTempPath()));
        Assert.Equal(Path.GetFullPath("models/custom.bin", Path.GetTempPath()), options.ModelPath);
        Assert.Equal(4, options.Threads);
        Assert.False(options.UseGpu);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(33)]
    public void OptionsRejectInvalidThreadsBeforeNativeInitialization(int threads)
    {
        var options = new WhisperOptions("missing.bin", threads);
        var error = Assert.Throws<SonatryException>(() => options.Validate());
        Assert.Equal("invalid_plugin_setting", error.Code);
    }

    [Fact]
    public void InvalidSettingsDoNotOverwriteConfigurationAndHandEditedValuesAreRejected()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "sonatry.json");
        var service = new ConfigurationService(path, BuiltInPlugins.Catalog);
        service.Initialize(BuiltInPlugins.Defaults());
        var original = File.ReadAllText(path);
        foreach (var (key, value) in new[] { ("threads", "0"), ("threads", "33"), ("useGpu", "maybe"), ("modelPath", "") })
        {
            Assert.Throws<SonatryException>(() => service.SetPlugin("whisper", key, value));
            Assert.Equal(original, File.ReadAllText(path));
        }
        var handEdited = service.Load();
        handEdited.Plugins["whisper"].Settings["threads"] = "0";
        var failure = Assert.Throws<SonatryException>(() => HostRuntime.Create(handEdited, path, BuiltInPlugins.Catalog));
        Assert.Equal("invalid_plugin_setting", failure.Code);
    }

    [Fact]
    public void WhisperInstancesRegisterIndependentNativeSettings()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "sonatry.json");
        var service = new ConfigurationService(path, BuiltInPlugins.Catalog);
        service.Initialize(BuiltInPlugins.Defaults());
        service.AddPlugin("whisper-second", "whisper");
        service.SetPlugin("whisper-second", "modelPath", "models/second.bin");
        service.SetPlugin("whisper-second", "threads", "2");
        service.SetPlugin("whisper-second", "useGpu", "true");
        service.EnablePlugin("whisper-second", true);
        var configuration = service.Load();
        var services = new ServiceCollection();
        BuiltInPlugins.Catalog.RegisterAll(services, configuration, directory.Path);
        var modules = services.Where(descriptor => descriptor.ServiceType == typeof(NativeModuleRegistration))
            .Select(descriptor => descriptor.ImplementationInstance).OfType<NativeModuleRegistration>()
            .ToDictionary(module => module.Id);
        var first = modules["whisper"];
        var second = modules["whisper-second"];
        Assert.NotSame(first.Settings, second.Settings);
        Assert.Equal("whisper", second.Type);
        Assert.Equal(4, first.Settings["threads"]!.GetValue<long>());
        Assert.False(first.Settings["useGpu"]!.GetValue<bool>());
        Assert.Equal(2, second.Settings["threads"]!.GetValue<long>());
        Assert.True(second.Settings["useGpu"]!.GetValue<bool>());
        Assert.Equal("models/second.bin", second.Settings["modelPath"]!.GetValue<string>());
        Assert.NotEqual(first.Settings["modelPath"]!.GetValue<string>(), second.Settings["modelPath"]!.GetValue<string>());
        Assert.Equal("auto", configuration.Profiles["local"].Language);
        Assert.Equal(30, configuration.Profiles["local"].ChunkSeconds);
    }
}
