using System.Text.Json;

namespace Sonatry.Tests;

internal sealed class LegacyQueryFixture : ISessionQuery
{
    public SessionQueryDefinition Definition { get; } = new("legacy", "Legacy read", "legacy-cli", "legacy-mcp");
    public int Calls { get; private set; }
    public ValueTask<JsonElement> ReadAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(JsonSerializer.SerializeToElement(new { sessionId, calls = ++Calls }));
    }
}
