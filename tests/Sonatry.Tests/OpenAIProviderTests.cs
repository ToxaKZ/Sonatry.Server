using System.Net;
using System.Text;
using System.Text.Json;
using Sonatry.Configuration;
using Sonatry.Providers.OpenAI;
using Xunit;

namespace Sonatry.Tests;

public sealed class OpenAIProviderTests
{
    [Fact]
    public async Task ResponsesAdapterUsesReferencedCredentialOwnSettingsAndStrictJsonWithoutStorageOrTools()
    {
        using var temporary = new TemporaryDirectory();
        var credentials = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        credentials.Set("fake-openai", "fake-test-token");
        string? payload = null;
        string? authorization = null;
        Uri? endpoint = null;
        using var handler = new OpenAIStubHandler(async (message, token) =>
        {
            endpoint = message.RequestUri;
            authorization = message.Headers.Authorization?.ToString();
            payload = await message.Content!.ReadAsStringAsync(token);
            return Response(Completed("{\"result\":\"ok\"}"));
        });
        using var http = new HttpClient(handler);
        var options = Options() with { InstanceId = "meeting-sol", ReasoningEffort = "high", Verbosity = "medium", MaxOutputTokens = 1024 };
        var provider = new OpenAIProvider(http, options, credentials);
        var result = await provider.GenerateJsonAsync(Request(), default);

        Assert.Equal("{\"result\":\"ok\"}", result);
        Assert.Equal("http://127.0.0.1/v1/responses", endpoint!.AbsoluteUri);
        Assert.Equal("Bearer fake-test-token", authorization);
        Assert.DoesNotContain("fake-test-token", payload!);
        using var body = JsonDocument.Parse(payload!);
        Assert.Equal("gpt-6.1-sol", body.RootElement.GetProperty("model").GetString());
        Assert.False(body.RootElement.GetProperty("store").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("tools", out _));
        Assert.Equal(1024, body.RootElement.GetProperty("max_output_tokens").GetInt32());
        Assert.Equal("high", body.RootElement.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.Equal("medium", body.RootElement.GetProperty("text").GetProperty("verbosity").GetString());
        Assert.True(body.RootElement.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
        Assert.Equal("meeting-sol", provider.Descriptor.Id);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task RemoteOptInAndMissingCredentialAreCheckedBeforeSending()
    {
        using var handler = new OpenAIStubHandler((_, _) => Task.FromResult(Response(Completed("{}"))));
        using var http = new HttpClient(handler);
        var disabled = new OpenAIProvider(http, Options() with { BaseUrl = new Uri("https://api.openai.com/v1/"), AllowRemote = false });
        Assert.Equal("remote_provider_disabled", (await Assert.ThrowsAsync<SonatryException>(() => disabled.GenerateJsonAsync(Request(), default))).Code);
        var missing = new OpenAIProvider(http, Options());
        Assert.Equal("provider_key_missing", (await Assert.ThrowsAsync<SonatryException>(() => missing.GenerateJsonAsync(Request(), default))).Code);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task EnvironmentFallbackUsesOnlyTheConfiguredVariable()
    {
        var name = "SONATRY_FAKE_TEST_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        string? authorization = null;
        using var handler = new OpenAIStubHandler((message, _) =>
        {
            authorization = message.Headers.Authorization?.Parameter;
            return Task.FromResult(Response(Completed("{}")));
        });
        using var http = new HttpClient(handler);
        try
        {
            Environment.SetEnvironmentVariable(name, "fake-environment-token");
            var provider = new OpenAIProvider(http, Options() with { CredentialName = null, ApiKeyEnvironmentVariable = name });
            await provider.GenerateJsonAsync(Request(), default);
            Assert.Equal("fake-environment-token", authorization);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Theory]
    [InlineData("{\"status\":\"incomplete\",\"output\":[]}", "provider_incomplete")]
    [InlineData("{\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"refusal\",\"refusal\":\"declined\"}]}]}", "provider_refusal")]
    [InlineData("{\"status\":\"completed\",\"output\":[]}", "provider_empty")]
    [InlineData("not-json", "invalid_provider_response")]
    public async Task ResponsesHandleRefusalIncompleteEmptyAndMalformedContent(string response, string code)
    {
        using var temporary = new TemporaryDirectory();
        var credentials = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        credentials.Set("fake-openai", "fake-test-token");
        using var handler = new OpenAIStubHandler((_, _) => Task.FromResult(Response(response)));
        using var http = new HttpClient(handler);
        var provider = new OpenAIProvider(http, Options(), credentials);
        Assert.Equal(code, (await Assert.ThrowsAsync<SonatryException>(() => provider.GenerateJsonAsync(Request(), default))).Code);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ProviderDoesNotRetryAndNeverCopiesErrorResponseIntoExceptions()
    {
        using var temporary = new TemporaryDirectory();
        var credentials = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        credentials.Set("fake-openai", "fake-test-token");
        using var handler = new OpenAIStubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        { Content = new StringContent("server echoed fake-test-token") }));
        using var http = new HttpClient(handler);
        var provider = new OpenAIProvider(http, Options(), credentials);
        var error = await Assert.ThrowsAsync<SonatryException>(() => provider.GenerateJsonAsync(Request(), default));
        Assert.Equal("provider_http_error", error.Code);
        Assert.DoesNotContain("fake-test-token", error.ToString());
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ProviderBoundsOutputAndDistinguishesTimeoutFromCallerCancellation()
    {
        using var temporary = new TemporaryDirectory();
        var credentials = new FileCredentialStore(Path.Combine(temporary.Path, ".credentials"));
        credentials.Set("fake-openai", "fake-test-token");
        using var largeHandler = new OpenAIStubHandler((_, _) => Task.FromResult(Response(new string('x', 2048))));
        using var largeHttp = new HttpClient(largeHandler);
        var bounded = new OpenAIProvider(largeHttp, Options() with { MaxResponseBytes = 1024 }, credentials);
        Assert.Equal("provider_response_limit", (await Assert.ThrowsAsync<SonatryException>(() => bounded.GenerateJsonAsync(Request(), default))).Code);

        using var slowHandler = new OpenAIStubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Response(Completed("{}"));
        });
        using var slowHttp = new HttpClient(slowHandler);
        var slow = new OpenAIProvider(slowHttp, Options() with { TimeoutSeconds = 1 }, credentials);
        Assert.Equal("provider_timeout", (await Assert.ThrowsAsync<SonatryException>(() => slow.GenerateJsonAsync(Request(), default))).Code);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow.GenerateJsonAsync(Request(), cancellation.Token));
        Assert.Equal(1, slowHandler.Calls);
    }

    private static OpenAIProviderOptions Options() => new(
        BaseUrl: new Uri("http://127.0.0.1/v1/"),
        CredentialName: "fake-openai",
        ApiKeyEnvironmentVariable: null);

    private static JsonGenerationRequest Request() => new("System instruction", "Public test input",
        JsonSerializer.SerializeToElement(new { type = "object", properties = new { result = new { type = "string" } }, required = new[] { "result" }, additionalProperties = false }));

    private static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK)
    { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Completed(string json) => JsonSerializer.Serialize(new
    {
        status = "completed",
        output = new object[]
        {
            new { type = "reasoning", summary = Array.Empty<object>() },
            new { type = "message", content = new[] { new { type = "output_text", text = json } } }
        }
    });
}
