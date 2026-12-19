using Microsoft.Extensions.DependencyInjection;


using Sonatry.Configuration;

using Sonatry.Presentation;


namespace Sonatry.Tests;

internal sealed class TestPlugin(PostControl? control = null) : IHostPlugin
{
    public PluginDefinition Definition => new("test-panel", "recognizer", "External test plugin", []);
    public void Register(IServiceCollection services, string id, PluginInstance instance, PluginContext context)
    {
        services.RegisterNativeModule(id, new("whisper", true, new() { ["modelPath"] = Environment.GetEnvironmentVariable("SONATRY_TEST_MODEL") ?? "not-downloaded.bin" }),
            new("whisper", "recognizer", "Native test metadata", [new("modelPath", "Model")]), ModuleKind.SpeechRecognizer);
        if (id == "custom-panel") services.AddSingleton<IPanelProvider>(new ExternalTestPanel());
        if (control is not null && id is "slow" or "failure")
        {
            services.AddKeyedTransient<ISegmentPostprocessor>(id, (_, _) => new TestPostprocessor(control, id == "failure"));
        }
    }
}
