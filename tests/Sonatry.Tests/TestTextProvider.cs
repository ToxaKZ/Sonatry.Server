namespace Sonatry.Tests;

internal sealed class TestTextProvider(Func<JsonGenerationRequest, string> generate) : ITextGenerationProvider
{
    public TextProviderDescriptor Descriptor => new("test", "deterministic", true);
    public int Calls { get; private set; }
    public List<JsonGenerationRequest> Requests { get; } = [];
    public Task<string> GenerateJsonAsync(JsonGenerationRequest request, CancellationToken token)
    { token.ThrowIfCancellationRequested(); Calls++; Requests.Add(request); return Task.FromResult(generate(request)); }
}
