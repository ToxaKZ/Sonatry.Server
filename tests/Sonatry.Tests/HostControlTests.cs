using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Api;
using Sonatry.Application;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Presentation;
using Xunit;

namespace Sonatry.Tests;

public sealed class HostControlTests
{
    [Fact]
    public async Task ServerAndEmbeddedUseTheSameHandlersAndNativeArchive()
    {
        await using var fixture = new ManagedDownloadsFixture();
        var control = fixture.Workspace.Control;
        var document = fixture.SeedMeeting();
        var common = control.Operations.List(["read", "control", "configure"]);
        var server = fixture.Catalog.List(fixture.Owner);
        Assert.All(common, definition => Assert.Equal(JsonSerializer.Serialize(definition),
            JsonSerializer.Serialize(server.Single(candidate => candidate.Id == definition.Id))));
        Assert.DoesNotContain(common, definition => definition.Id.StartsWith("imports.", StringComparison.Ordinal) || definition.Id == "sessions.events");
        Assert.True(common.Single(definition => definition.Id == "credentials.set").SensitiveInput);
        Assert.Equal("expectedRevision", common.Single(definition => definition.Id == "notes.set").RevisionField);

        var update = new { sessionId = document.Session.Id, text = "Public shared-control note", expectedRevision = 0 };
        var saved = await control.Operations.InvokeAsync("notes.set", Invoke(update));
        Assert.Equal(1, saved.GetProperty("revision").GetInt32());
        Assert.Equal(update.text, fixture.Server.Notes(fixture.Reader, document.Session.Id));
        var read = await fixture.Catalog.InvokeAsync(fixture.Reader, "notes.get", Invoke(new { sessionId = document.Session.Id }));
        Assert.Equal(saved.GetProperty("text").GetString(), read.GetProperty("text").GetString());
        var stale = await Assert.ThrowsAsync<SonatryException>(() => fixture.Catalog.InvokeAsync(fixture.Owner, "notes.set",
            Invoke(new { sessionId = document.Session.Id, text = "Changed with a stale revision", expectedRevision = 0 })));
        Assert.Equal("revision_conflict", stale.Code);
        var denied = await Assert.ThrowsAsync<SonatryException>(() => control.Operations.InvokeAsync("notes.set", Invoke(update), ["read"]));
        Assert.Equal("forbidden", denied.Code);
        var unconfirmed = await Assert.ThrowsAsync<SonatryException>(() => control.Operations.InvokeAsync("archive.delete", Invoke(new { sessionId = document.Session.Id })));
        Assert.Equal("confirmation_required", unconfirmed.Code);
        Assert.Equal(document.Session.Id, fixture.Archive.Get(document.Session.Id).Session.Id);

        var job = control.Jobs.Start(document.Session.Id, "shared-control-check", _ => Task.FromResult<Guid?>(null));
        Assert.Equal(job.Id, fixture.Server.Job(fixture.Reader, job.Id).Id);
    }

    [Fact]
    public async Task EmbeddedPluginOperationsPanelsAndSettingsShareOneOwnerAcrossReload()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var catalog = new PluginCatalog([new OperationTestPlugin()]);
        var settings = new ConfigurationService(path, () => catalog);
        settings.Initialize(new(1, new() { ["sample"] = new("operation-test", true, new()) }, new() { ["local"] = new() }));
        HostRuntime Create(HostConfiguration configuration) => HostRuntime.Create(configuration, path, catalog,
            (services, _) => services.AddSingleton<IPanelProvider, ExternalTestPanel>());
        await using var control = new HostControlService(Create(settings.Load()), settings, Create);
        var result = await control.Operations.InvokeAsync("plugin.sample.echo", Invoke(new { text = "Embedded" }));
        Assert.Equal("Embedded", result.GetString());
        Assert.Contains(control.Actions.Panels(HostIdentity.Local, "session"), panel => panel.Id == "external-panel");
        var panel = await control.Operations.InvokeAsync("panels.read", Invoke(new { panelId = "external-panel", screen = "session" }));
        Assert.Equal("External plugin content", panel.GetProperty("content").GetProperty("blocks")[0].GetProperty("text").GetString());

        var snapshot = control.Configuration();
        var configuration = snapshot.Configuration;
        configuration.Plugins["sample"] = configuration.Plugins["sample"] with { Enabled = false };
        await control.Operations.InvokeAsync("config.update", Invoke(new ConfigurationUpdate(configuration, false) { ExpectedRevision = snapshot.Revision }));
        Assert.True(control.Configuration().PendingReload);
        Assert.Contains(control.Operations.List(["read"]), operation => operation.Id == "plugin.sample.echo");
        var stale = await Assert.ThrowsAsync<SonatryException>(() => control.Operations.InvokeAsync("config.update",
            Invoke(new ConfigurationUpdate(configuration, false) { ExpectedRevision = snapshot.Revision })));
        Assert.Equal("revision_conflict", stale.Code);
        await control.Operations.InvokeAsync("config.reload", Invoke(new { }));
        Assert.DoesNotContain(control.Operations.List(["read"]), operation => operation.Id == "plugin.sample.echo");
        Assert.False(control.Configuration().PendingReload);
    }

    [Fact]
    public async Task ShutdownCancelsPluginOperationsAndReleasesTheRuntimeExactlyOnce()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var settings = new ConfigurationService(path, () => new([]));
        settings.Initialize(new(1, new(), new() { ["local"] = new() }));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new HostDisposalProbe();
        HostRuntime Create(HostConfiguration configuration)
        {
            var runtime = HostRuntime.Create(configuration, path, settings.ReadCatalog(), (services, _) =>
            {
                services.AddSingleton(_ => probe);
                services.AddSingleton<IOperationHandler>(new JsonOperation<EmptyOperationInput, bool>(
                    "test.wait", "Wait", "Wait", "test", ["read"], async (_, _, token) =>
                    {
                        started.TrySetResult();
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                        return true;
                    }));
            });
            _ = runtime.Services.GetRequiredService<HostDisposalProbe>();
            return runtime;
        }
        var control = new HostControlService(Create(settings.Load()), settings, Create);
        var pending = control.Operations.InvokeAsync("test.wait", Invoke(new { }));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(control.Busy());
        Assert.Equal("host_busy", (await Assert.ThrowsAsync<SonatryException>(() => control.ReloadAsync())).Code);
        await control.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await control.DisposeAsync();
        Assert.Equal(1, probe.Disposals);
        Assert.Throws<ObjectDisposedException>(() => control.Configuration());
        Assert.Throws<ObjectDisposedException>(() => control.RegisterInput("missing.wav"));
    }

    [Fact]
    public async Task RepeatedImportsOfOnePathShareARegistryEntry()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var settings = new ConfigurationService(path, () => new([]));
        settings.Initialize(new(1, new(), new() { ["local"] = new() }));
        HostRuntime Create(HostConfiguration configuration) => HostRuntime.Create(configuration, path, settings.ReadCatalog());
        await using var control = new HostControlService(Create(settings.Load()), settings, Create);
        var first = Path.Combine(directory.Path, "first.wav");
        var second = Path.Combine(directory.Path, "second.wav");
        File.WriteAllBytes(first, []);
        File.WriteAllBytes(second, []);
        var id = control.RegisterInput(first);
        Assert.Equal(id, control.RegisterInput(Path.Combine(directory.Path, ".", "first.wav")));
        Assert.NotEqual(id, control.RegisterInput(second));
        File.Delete(first);
        Assert.Equal("not_found", Assert.Throws<SonatryException>(() => control.RegisterInput(first)).Code);
    }

    [Fact]
    public async Task CanceledOperationsCanStillUseRuntimeServicesDuringCleanup()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var settings = new ConfigurationService(path, () => new([]));
        settings.Initialize(new(1, new(), new() { ["local"] = new() }));
        var probe = new HostDisposalProbe();
        HostRuntime Create(HostConfiguration configuration) => HostRuntime.Create(configuration, path,
            settings.ReadCatalog(), (services, _) => services.AddSingleton(_ => probe));
        await using var control = new HostControlService(Create(settings.Load()), settings, Create);
        var token = control.Lifetime;
        var pending = control.UseAsync(async runtime =>
        {
            _ = runtime.Services.GetRequiredService<HostDisposalProbe>();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Allow shutdown to advance while the operation is cleaning up.
                await Task.WhenAny(probe.Started.Task, Task.Delay(100));
            }
            return runtime.Services.GetRequiredService<HostDisposalProbe>();
        });
        await control.DisposeAsync();
        Assert.Same(probe, await pending);
        Assert.Equal(1, probe.Disposals);
    }

    [Fact]
    public async Task ClosingDuringReloadDisposesTheReplacementAsWellAsTheOldRuntime()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var settings = new ConfigurationService(path, () => new([]));
        settings.Initialize(new(1, new(), new() { ["local"] = new() }));
        var old = new HostDisposalProbe(wait: true);
        var replacement = new HostDisposalProbe();
        var creations = 0;
        HostRuntime Create(HostConfiguration configuration)
        {
            var probe = creations++ == 0 ? old : replacement;
            var runtime = HostRuntime.Create(configuration, path, settings.ReadCatalog(),
                (services, _) => services.AddSingleton(_ => probe));
            _ = runtime.Services.GetRequiredService<HostDisposalProbe>();
            return runtime;
        }
        var control = new HostControlService(Create(settings.Load()), settings, Create);
        var reload = control.ReloadAsync();
        await old.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var close = control.DisposeAsync().AsTask();
        Assert.False(close.IsCompleted);
        old.Release.TrySetResult();
        await Task.WhenAll(reload, close).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, old.Disposals);
        Assert.Equal(1, replacement.Disposals);
    }

    [Fact]
    public async Task APluginCannotShadowABuiltInHiddenByTheCallersPermissions()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "config.json");
        var settings = new ConfigurationService(path, () => new([]));
        settings.Initialize(new(1, new(), new() { ["local"] = new() }));
        HostRuntime Create(HostConfiguration configuration) => HostRuntime.Create(configuration, path, settings.ReadCatalog(),
            (services, _) => services.AddSingleton<IOperationHandler>(new JsonOperation<EmptyOperationInput, bool>(
                "config.get", "Shadow", "Shadow", "test", ["configure"], (_, _, _) => ValueTask.FromResult(true))));
        await using var control = new HostControlService(Create(settings.Load()), settings, Create);
        Assert.Equal("duplicate_operation", Assert.Throws<SonatryException>(() => control.Operations.List(["read"])).Code);
        var failure = await Assert.ThrowsAsync<SonatryException>(() => control.Operations.InvokeAsync("sessions.list", Invoke(new { }), ["read"]));
        Assert.Equal("duplicate_operation", failure.Code);
    }

    private static OperationInvocation Invoke<T>(T input) => new(JsonSerializer.SerializeToElement(input, ApiJson.Options));
}
