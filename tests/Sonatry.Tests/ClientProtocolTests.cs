using System.Net;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Client;
using Sonatry.Tui;
using Xunit;

namespace Sonatry.Tests;

public sealed class ClientProtocolTests
{
    [Fact]
    public async Task AnotherLocalServiceCannotBeMistakenForAnEmptySonatryHost()
    {
        using var http = new HttpClient(new StubHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new StringContent("{\"name\":\"another-service\"}") })));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token");
        var error = await Assert.ThrowsAsync<IOException>(() => client.GetCapabilitiesAsync());
        Assert.Contains("server URL and port", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, ApiPaths.ClientPrefix)]
    [InlineData(HttpStatusCode.NotFound, ApiPaths.PublicPrefix)]
    public async Task CliNegotiatesThePrefixBeforeSendingEachWriteOnce(HttpStatusCode probeStatus, string prefix)
    {
        var paths = new List<(HttpMethod Method, string Path)>();
        var revisions = new List<int>();
        using var http = new HttpClient(new StubHttpHandler(async (request, token) =>
        {
            Assert.Equal("cli", Assert.Single(request.Headers.GetValues(ApiPaths.ClientHeader)));
            var path = request.RequestUri!.AbsolutePath;
            paths.Add((request.Method, path));
            if (request.Content is not null)
            {
                using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(token));
                revisions.Add(body.RootElement.GetProperty("expectedRevision").GetInt32());
            }
            return path == ApiPaths.ClientPrefix + ApiPaths.ClientProbe
                ? new HttpResponseMessage(probeStatus)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"text\":\"saved\",\"revision\":1}") };
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token")
        { ClientInterface = "cli" };
        var id = Guid.NewGuid();
        await client.SetNotesAsync(id, "First", expectedRevision: 0);
        await client.SetNotesAsync(id, "Second", expectedRevision: 1);
        Assert.Equal(
        [
            (HttpMethod.Get, ApiPaths.ClientPrefix + ApiPaths.ClientProbe),
            (HttpMethod.Put, $"{prefix}/archive/{id}/notes"),
            (HttpMethod.Put, $"{prefix}/archive/{id}/notes")
        ], paths);
        Assert.Equal(new[] { 0, 1 }, revisions);
    }

    [Fact]
    public async Task RemoteTuiReadsArtifactHistoryInHostSizedPages()
    {
        var sessionId = Guid.NewGuid();
        var artifacts = Enumerable.Range(1, 13).Select(i => new DerivedArtifact(
            Guid.NewGuid(), sessionId, "test", "translation", i, "synthetic", [],
            new("test", "none", true), DateTimeOffset.UtcNow, JsonSerializer.SerializeToElement(new { i }))).ToArray();
        var address = new Uri("http://127.0.0.1:12345");
        var calls = 0;
        using var http = new HttpClient(new StubHttpHandler((request, _) =>
        {
            var offset = 2 + 10 * calls++;
            Assert.Equal($"?kind=translation&offset={offset}&limit=10", request.RequestUri!.Query);
            var page = artifacts.Skip(offset).Take(10);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(page, ApiJson.Options))
            });
        }));
        await using var backend = new RemoteTuiBackend(new SonatryClient(http, address, "synthetic-host-token"), address);

        var actual = await backend.ArtifactsAsync(sessionId, "translation", offset: 2);

        Assert.Equal(2, calls);
        Assert.Equal(artifacts.Skip(2).Select(a => a.Id), actual.Select(a => a.Id));
    }

    [Fact]
    public async Task PanelReadsAndActionsKeepExactSourceContextWithoutUploadingTranscript()
    {
        var sources = new[] { new SourceReference(Guid.NewGuid(), 3) };
        var requests = new List<(string Path, JsonElement Body)>();
        using var http = new HttpClient(new StubHttpHandler(async (request, token) =>
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            requests.Add((request.RequestUri!.AbsolutePath, body.RootElement.Clone()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(request.RequestUri.AbsolutePath.EndsWith("actions", StringComparison.Ordinal) ? "{}" : "[]") };
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token");
        var sessionId = Guid.NewGuid();
        await client.ReadPanelsAsync(new("session", sessionId) { Sources = sources, SelectedSource = sources[0] });
        await client.InvokePanelActionAsync("external", new("session", sessionId, "mark", new Dictionary<string, string>())
        { Sources = sources, SelectedSource = sources[0] });
        Assert.Equal(new[] { ApiPaths.PublicPrefix + "/panels/read", ApiPaths.PublicPrefix + "/panels/external/actions" }, requests.Select(request => request.Path));
        foreach (var request in requests)
        {
            Assert.Equal(sessionId, request.Body.GetProperty("sessionId").GetGuid());
            Assert.Equal(sources, JsonSerializer.Deserialize<SourceReference[]>(request.Body.GetProperty("sources"), ApiJson.Options));
            Assert.Equal(sources[0], JsonSerializer.Deserialize<SourceReference>(request.Body.GetProperty("selectedSource"), ApiJson.Options));
            Assert.False(request.Body.TryGetProperty("session", out _));
            Assert.False(request.Body.TryGetProperty("transcript", out _));
        }
    }

    [Fact]
    public async Task ADisabledClientCannotFallBackToThePublicApi()
    {
        using var http = new HttpClient(new StubHttpHandler((request, _) =>
        {
            Assert.Equal(ApiPaths.ClientPrefix + ApiPaths.ClientProbe, request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
            { Content = new StringContent("{\"code\":\"interface_disabled\",\"message\":\"Disabled\",\"correlationId\":\"test\"}") });
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token")
        { ClientInterface = "tui" };
        var error = await Assert.ThrowsAsync<SonatryClientException>(() => client.GetCapabilitiesAsync());
        Assert.Equal("interface_disabled", error.Problem.Code);
    }
}
