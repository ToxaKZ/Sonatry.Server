using Microsoft.Extensions.DependencyInjection;
using Sonatry.Asr.Whisper;
using Sonatry.Configuration;
using Sonatry.Presentation;

namespace Sonatry.Tests;

internal sealed class TestPlugin(PostControl? control = null) : IHostPlugin
{
    public PluginDefinition Definition => new("test-panel", "recognizer", "External test plugin", []);
    public void Register(IServiceCollection services, string id, PluginInstance instance, PluginContext context)
    {
        RegisterRecognizer(services, id);
        if (id == "custom-panel") services.AddSingleton<IPanelProvider>(new ExternalTestPanel());
        if (control is not null && id is "slow" or "failure")
        {
            services.AddKeyedTransient<ISegmentPostprocessor>(id, (_, _) => new TestPostprocessor(control, id == "failure"));
        }
    }

    internal static void RegisterRecognizer(IServiceCollection services, string id)
    {
        // Multiple test sessions decode audio concurrently on small CI runners.
        var instance = new PluginInstance("whisper", true, new()
        {
            ["modelPath"] = Environment.GetEnvironmentVariable("SONATRY_TEST_MODEL") ?? "not-downloaded.bin",
            ["threads"] = "1",
            ["useGpu"] = "false"
        });
        services.RegisterNativeModule(id, instance, WhisperPluginDefinition.Definition, ModuleKind.SpeechRecognizer);
    }
}
