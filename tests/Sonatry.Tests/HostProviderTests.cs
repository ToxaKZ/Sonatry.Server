using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sonatry.Configuration;
using Sonatry.Net.Host;
using Sonatry.Providers.OpenAICompatible;
using Xunit;

namespace Sonatry.Tests;

public sealed class HostProviderTests
{
    [Fact]
    public async Task ProviderDoesNotResendTranscriptOnRedirect()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        await using var server = builder.Build();
        server.MapPost("/chat/completions", () => Results.Redirect("/other", preserveMethod: true));
        server.MapPost("/other", () => Results.Ok());
        server.Urls.Add("http://127.0.0.1:0");
        await server.StartAsync();

        using var directory = new TemporaryDirectory();
        var config = new HostConfiguration(1, new() { ["test"] = new("minimal-runtime", true, new()) }, new() { ["local"] = new() });
        await using var runtime = HostRuntime.Create(config, Path.Combine(directory.Path, "host.json"), new([new MinimalRuntimeTestPlugin()]));
        var provider = new OpenAICompatibleProvider(runtime.Services.GetRequiredService<HttpClient>(),
            new(new Uri(Assert.Single(server.Urls) + "/"), "test"));
        var request = new JsonGenerationRequest("System", "Synthetic transcript", JsonSerializer.SerializeToElement(new { type = "object" }));
        var error = await Assert.ThrowsAsync<SonatryException>(() => provider.GenerateJsonAsync(request, default));
        Assert.Equal("provider_http_error", error.Code);
        Assert.Contains("307", error.Message);
    }
}
