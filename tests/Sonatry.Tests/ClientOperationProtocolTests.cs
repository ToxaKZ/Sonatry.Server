using System.Net;
using System.Text.Json;
using Sonatry.Api;
using Sonatry.Client;
using Xunit;

namespace Sonatry.Tests;

public sealed class ClientOperationProtocolTests
{
    [Fact]
    public async Task CatalogAndInvocationUseTheSameAuthenticatedClientTransport()
    {
        var calls = new List<string>();
        var definition = new OperationDefinition("external.stats", 1, "Stats", "Description", "plugin",
            JsonSerializer.SerializeToElement(new { type = "object" }), JsonSerializer.SerializeToElement(new { type = "object" }), ["read"]);
        using var http = new HttpClient(new StubHttpHandler(async (request, token) =>
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("synthetic-host-token", request.Headers.Authorization?.Parameter);
            Assert.Equal("tui", Assert.Single(request.Headers.GetValues(ApiPaths.ClientHeader)));
            var path = request.RequestUri!.AbsolutePath;
            calls.Add(path);
            if (path.EndsWith("/connect", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.NoContent);
            object result;
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(token);
                var invocation = JsonSerializer.Deserialize<OperationInvocation>(body, ApiJson.Options)!;
                Assert.True(invocation.Confirmed);
                Assert.Equal(3, invocation.Input.GetProperty("minimumWords").GetInt32());
                result = new { total = 7 };
            }
            else result = path.EndsWith("/external.stats", StringComparison.Ordinal) ? definition : new[] { definition };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(result, ApiJson.Options)) };
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token") { ClientInterface = "tui" };

        Assert.Equal(definition.Id, Assert.Single(await client.ListOperationsAsync()).Id);
        Assert.Equal(definition.Id, (await client.DescribeOperationAsync(definition.Id)).Id);
        var result = await client.InvokeOperationAsync(definition.Id, new(JsonSerializer.SerializeToElement(new { minimumWords = 3 }), Confirmed: true));
        Assert.Equal(7, result.GetProperty("total").GetInt32());
        Assert.Equal([
            "/client/v1/connect", "/client/v1/operations", "/client/v1/operations/external.stats", "/client/v1/operations/external.stats/invoke"
        ], calls);
    }

    [Fact]
    public async Task ManagedDownloadUsesAnIdAndWritesTheExactBytes()
    {
        using var directory = new TemporaryDirectory();
        var id = Guid.NewGuid();
        byte[] bytes = [0, 1, 2, 3, 255];
        using var http = new HttpClient(new StubHttpHandler((request, _) =>
        {
            Assert.Equal($"/api/v1/downloads/{id}", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }));
        using var client = new SonatryClient(http, new Uri("http://127.0.0.1:12345"), "synthetic-host-token");
        var path = Path.Combine(directory.Path, "nested", "result.bin");

        await client.DownloadAsync(id, path);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }
}
