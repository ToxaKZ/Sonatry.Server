using Sonatry.Composition;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Xunit;

namespace Sonatry.Tests;

public sealed class InterfaceSettingsTests
{
    [Fact]
    public void DefaultAndExplicitInterfaceSelectionsPreserveProcessingSettings()
    {
        using var directory = new TemporaryDirectory();
        var settings = new ConfigurationService(Path.Combine(directory.Path, "sonatry.json"), BuiltInPlugins.Catalog);
        settings.Initialize(BuiltInPlugins.Defaults());
        Assert.Equal(new InterfaceSettings(Tui: true, Cli: true, Mcp: false), InterfaceSettings.From(settings.Load()));
        Assert.False(settings.Load().Interfaces!.Http);
        Assert.False(settings.Load().Interfaces!.Web);
        Assert.False(InterfaceSettings.From(settings.Load(), legacyMcpControl: true).Mcp);

        settings.SaveInterfaces(new(Tui: false, Cli: false, Mcp: true));
        var mcpOnly = InterfaceSettings.From(settings.Load());
        Assert.True(mcpOnly.Mcp);
        Assert.Equal("interface_disabled", Assert.Throws<SonatryException>(() => mcpOnly.Require("tui")).Code);
        Assert.Equal("interface_disabled", Assert.Throws<SonatryException>(() => mcpOnly.Require("cli")).Code);

        settings.SetInterfaceEnabled("cli", true);
        var saved = settings.Load();
        Assert.Equal(new InterfaceSettings(Tui: false, Cli: true, Mcp: true), saved.Interfaces);
        Assert.True(saved.Plugins["whisper"].Enabled);
        Assert.Equal("local", saved.ActiveProfile);

        settings.SaveInterfaces(new(Tui: false, Cli: false, Mcp: false, Http: true));
        Assert.True(InterfaceSettings.From(settings.Load()).IsEnabled("http"));
        settings.SetInterfaceEnabled("http", false);
        Assert.False(InterfaceSettings.From(settings.Load()).IsEnabled("http"));
        settings.SetInterfaceEnabled("web", true);
        Assert.True(InterfaceSettings.From(settings.Load()).IsEnabled("web"));
        Assert.NotNull(typeof(InterfaceSettings).GetConstructor([typeof(bool), typeof(bool), typeof(bool), typeof(bool)]));
    }

    [Fact]
    public void LegacyConfigCanStillUseTheExplicitMcpControlFlag()
    {
        var legacy = BuiltInPlugins.Defaults() with { Interfaces = null };
        Assert.False(InterfaceSettings.From(legacy).Mcp);
        Assert.True(InterfaceSettings.From(legacy, legacyMcpControl: true).Mcp);
    }
}
