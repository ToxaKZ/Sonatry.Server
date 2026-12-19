using Sonatry.Composition;
using System.Reflection;
using Sonatry.Analysis.Meetings;
using Sonatry.Asr.NemoStreaming;
using Sonatry.Asr.Parakeet;
using Sonatry.Asr.Qwen3;
using Sonatry.Asr.Whisper;
using Sonatry.Asr.WhisperTransformers;
using Sonatry.Audio.MacOS;
using Sonatry.Audio.Meter;
using Sonatry.Audio.Segmentation;
using Sonatry.Audio.Silero;
using Sonatry.Audio.Wav;
using Sonatry.Automation;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Providers.OpenAI;
using Sonatry.Providers.OpenAICompatible;
using Sonatry.Storage.Sqlite;
using Sonatry.Text.Llm;
using Sonatry.Text.Rules;
using Xunit;

namespace Sonatry.Tests;

public sealed class ModuleMetadataTests
{
    private static IReadOnlyList<PluginDefinition> ModuleDefinitions()
    {
        Assembly[] assemblies =
        [
            typeof(WavPluginDefinition).Assembly, typeof(WhisperPluginDefinition).Assembly,
            typeof(ParakeetPluginDefinition).Assembly, typeof(Qwen3PluginDefinition).Assembly,
            typeof(NemoStreamingPluginDefinition).Assembly, typeof(WhisperTransformersPluginDefinition).Assembly,
            typeof(FixedDurationPluginDefinition).Assembly, typeof(MacOSCapturePluginDefinitions).Assembly,
            typeof(SileroVadPluginDefinition).Assembly,
            typeof(AudioMeterPluginDefinition).Assembly, typeof(SqlitePluginDefinition).Assembly,
            typeof(OpenAIPluginDefinition).Assembly, typeof(OpenAICompatiblePluginDefinition).Assembly,
            typeof(MeetingAnalysisPluginDefinition).Assembly, typeof(SegmentLlmPluginDefinition).Assembly,
            typeof(NameMentionPluginDefinition).Assembly, typeof(FollowUpPluginDefinition).Assembly
        ];
        foreach (var assembly in assemblies)
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name is
                "Sonatry.Core" or "Sonatry.Net.Host" or "Sonatry.Composition" or "Sonatry.Terminal" or "Terminal.Gui");
        return assemblies.SelectMany(assembly => assembly.GetExportedTypes())
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Static))
            .Where(property => property.PropertyType == typeof(PluginDefinition))
            .Select(property => (PluginDefinition)property.GetValue(null)!).ToArray();
    }

    [Fact]
    public void HostUsesDefinitionsFromModulesWithoutAHostOrUiDependency()
    {
        var definitions = ModuleDefinitions();
        Assert.Equal(BuiltInPlugins.Catalog.Types.Keys.Order(StringComparer.Ordinal), definitions.Select(d => d.Type).Order(StringComparer.Ordinal));
        foreach (var definition in definitions)
        {
            Assert.Same(definition, BuiltInPlugins.Catalog.Types[definition.Type].Definition);
            Assert.All(definition.Parameters, parameter => Assert.False(string.IsNullOrWhiteSpace(parameter.Help)));
        }
    }

    [Fact]
    public void GenericConfigurationCreatesInstancesFromModuleDefaults()
    {
        using var directory = new TemporaryDirectory();
        var settings = new ConfigurationService(Path.Combine(directory.Path, "config.json"), BuiltInPlugins.Catalog);
        settings.Initialize(BuiltInPlugins.Defaults());
        var index = 0;
        foreach (var definition in ModuleDefinitions())
        {
            var id = "metadata-" + index++;
            settings.AddPlugin(id, definition.Type);
            var instance = settings.Load().Plugins[id];
            Assert.Equal(definition.Parameters.Count, instance.Settings.Count);
            foreach (var parameter in definition.Parameters)
            {
                PluginParameterValidator.Validate(parameter, parameter.Default);
                Assert.Equal(parameter.Default, instance.Settings[parameter.Key]);
                settings.SetPlugin(id, parameter.Key, parameter.Default);
            }
        }
    }
}
