using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class TerminalRefreshLifecycleTests
{
    [Fact]
    public async Task SessionSelectionCancelsOldRefreshBeforePublishingNewSessionResults()
    {
        var backend = new TerminalExtensionBackend("read");
        var plugin = new CooperativeTuiRefreshPlugin();
        var registry = new TuiPluginRegistry(); registry.Register(plugin);
        using var shell = new TuiShell(new(backend, registry, backend.Capabilities));
        shell.SelectSession(backend.Session.Id);
        await plugin.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        shell.SelectSession(backend.OtherSession.Id);
        await plugin.Canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await UntilAsync(() => !plugin.Published.IsEmpty);
        Assert.All(plugin.Published, id => Assert.Equal(backend.OtherSession.Id, id));
        Assert.Equal(1, plugin.MaximumConcurrent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisablingOrDetachingCancelsThePendingRefresh(bool detach)
    {
        var backend = new TerminalExtensionBackend("read");
        var plugin = new CooperativeTuiRefreshPlugin();
        var registry = new TuiPluginRegistry(); registry.Register(plugin);
        using var shell = new TuiShell(new(backend, registry, backend.Capabilities));
        shell.SelectSession(backend.Session.Id);
        await plugin.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        if (detach) shell.Dispose(); else shell.SetModuleEnabled(plugin.Id, false);
        await plugin.Canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(plugin.Published);
        Assert.Equal(1, plugin.MaximumConcurrent);
    }

    [Fact]
    public async Task LegacyPluginIgnoringTimeoutCannotAccumulateOverlappingRefreshes()
    {
        var backend = new TerminalExtensionBackend("read");
        var plugin = new LegacyBlockingTuiRefreshPlugin();
        var registry = new TuiPluginRegistry(); registry.Register(plugin);
        using var shell = new TuiShell(new(backend, registry, backend.Capabilities));
        shell.SelectSession(backend.Session.Id);
        await plugin.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5300));
            shell.Refresh(); shell.SelectSession(backend.OtherSession.Id); shell.SetModuleEnabled(plugin.Id, false);
            shell.SetModuleEnabled(plugin.Id, true); shell.Refresh();
            Assert.Equal(1, plugin.Calls);
        }
        finally { plugin.Release.TrySetResult(); }
        await UntilAsync(() => { shell.Refresh(quiet: true); return plugin.Calls > 1; });
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }
}
