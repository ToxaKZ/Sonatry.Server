using Microsoft.Extensions.DependencyInjection;
using Sonatry.Audio.MacOS;
using Sonatry.Configuration;
using Xunit;

namespace Sonatry.Tests;

public sealed class MacOSCaptureHelperPathTests
{
    [Fact]
    public void ExistingConfigurationDefaultWinsOverTheBundledHelper()
    {
        using var directory = new TemporaryDirectory();
        var app = Path.Combine(directory.Path, "App.app", "Contents", "MacOS");
        var expected = Placeholder(Path.Combine(directory.Path, MacOSCaptureHelperPath.Default));
        Placeholder(Path.Combine(app, "..", "Helpers", "Sonatry Capture.app", "Contents", "MacOS", "Sonatry.Capture.MacOS"));
        Assert.Equal(expected, MacOSCaptureHelperPath.Resolve(MacOSCaptureHelperPath.Default, directory.Path, app));
    }

    [Fact]
    public void OnlyTheStandardDefaultFallsBackToBundledThenApplicationNative()
    {
        using var directory = new TemporaryDirectory();
        var app = Path.Combine(directory.Path, "App.app", "Contents", "MacOS");
        var bundled = Placeholder(Path.Combine(app, "..", "Helpers", "Sonatry Capture.app", "Contents", "MacOS", "Sonatry.Capture.MacOS"));
        var appNative = Placeholder(Path.Combine(app, MacOSCaptureHelperPath.Default));
        Assert.Equal(bundled, MacOSCaptureHelperPath.Resolve(MacOSCaptureHelperPath.Default, directory.Path, app));
        Assert.Equal(bundled, MacOSCaptureHelperPath.Resolve(MacOSCaptureHelperPath.Default, directory.Path,
            Path.Combine(directory.Path, "App.app", "Contents", "Resources", "app")));
        Assert.Equal(Path.Combine(directory.Path, "custom-helper"), MacOSCaptureHelperPath.Resolve("custom-helper", directory.Path, app));
        var absolute = Path.Combine(directory.Path, "other", "selected-helper");
        Assert.Equal(absolute, MacOSCaptureHelperPath.Resolve(absolute, directory.Path, app));
        File.Delete(bundled);
        Assert.Equal(appNative, MacOSCaptureHelperPath.Resolve(MacOSCaptureHelperPath.Default, directory.Path, app));
        File.Delete(appNative);
        Assert.Equal(Path.Combine(directory.Path, MacOSCaptureHelperPath.Default),
            MacOSCaptureHelperPath.Resolve(MacOSCaptureHelperPath.Default, directory.Path, app));
    }

    [Fact]
    public void CaptureDiscoveryAndNativeSourceReceiveTheSameResolvedPathWithoutMutatingConfiguration()
    {
        using var directory = new TemporaryDirectory();
        var helper = Placeholder(Path.Combine(directory.Path, MacOSCaptureHelperPath.Default));
        var instance = new PluginInstance("macos-microphone", true, new() { ["helperPath"] = MacOSCaptureHelperPath.Default });
        var configuration = new HostConfiguration(1, new() { ["mic"] = instance }, new() { ["local"] = new() });
        var catalog = new PluginCatalog([new MacOSMicrophonePlugin()]);
        var services = new ServiceCollection();
        catalog.RegisterAll(services, configuration, directory.Path);
        var capture = Assert.Single(services, service => service.ServiceType == typeof(MacOSCaptureDefinition));
        Assert.Equal(helper, Assert.IsType<MacOSCaptureDefinition>(capture.ImplementationInstance).HelperPath);
        var native = Assert.Single(services, service => service.ServiceType == typeof(NativeModuleRegistration));
        Assert.Equal(helper, Assert.IsType<NativeModuleRegistration>(native.ImplementationInstance).Settings["helperPath"]!.GetValue<string>());
        Assert.Equal(MacOSCaptureHelperPath.Default, instance.Settings["helperPath"]);
        Assert.Equal(MacOSCaptureHelperPath.Default, configuration.Plugins["mic"].Settings["helperPath"]);
    }

    private static string Placeholder(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "Resolver fixture; never executed.");
        return path;
    }
}
