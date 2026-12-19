using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Application;
using Sonatry.Configuration;
using Sonatry.Presentation;

namespace Sonatry.Samples;

public sealed class TranscriptStatsPlugin : IHostPlugin
{
    private static readonly PluginDefinition Settings = ReadDefinition();
    public PluginDefinition Definition => Settings;

    public void Register(IServiceCollection services, string instanceId, PluginInstance instance, PluginContext context)
    {
        var threshold = int.Parse(instance.Settings.GetValueOrDefault("minimumWords", Definition.Parameters[0].Default), CultureInfo.InvariantCulture);
        services.AddKeyedSingleton<TranscriptStatsQuery>(instanceId, (provider, _) =>
            new TranscriptStatsQuery(instanceId, threshold, provider.GetRequiredService<ISessionReader>()));
        services.AddSingleton<IPanelProvider>(provider => new TranscriptStatsPanel(provider.GetRequiredKeyedService<TranscriptStatsQuery>(instanceId)));
        services.AddSingleton<IPanelProvider>(provider => new TranscriptStatsInspector(provider.GetRequiredKeyedService<TranscriptStatsQuery>(instanceId)));
        services.AddSingleton<IPanelProvider>(provider => new TranscriptStatsAnnotations(provider.GetRequiredKeyedService<TranscriptStatsQuery>(instanceId)));
        services.AddSingleton<IOperationHandler>(provider => new JsonOperation<TranscriptStatsInput, TranscriptStats>(
            "plugin." + instanceId + ".statistics", "Статистика транскрипта · " + instanceId,
            "Количество финальных реплик и слов с учётом порога модуля.", "plugins", ["read"],
            (input, _, token) =>
            {
                token.ThrowIfCancellationRequested();
                return ValueTask.FromResult(provider.GetRequiredKeyedService<TranscriptStatsQuery>(instanceId).Read(input.SessionId));
            }, aliases: [new("query", instanceId), new("cli", instanceId), new("mcp", instanceId)]));
    }

    private static PluginDefinition ReadDefinition()
    {
        using var source = typeof(TranscriptStatsPlugin).Assembly.GetManifestResourceStream(PluginManifest.FileName)
            ?? throw new InvalidOperationException("The plugin manifest is missing.");
        return JsonSerializer.Deserialize<PluginManifest>(source, ConfigurationStore.JsonOptions)?.Definition
            ?? throw new InvalidOperationException("The plugin manifest has no definition.");
    }
}
