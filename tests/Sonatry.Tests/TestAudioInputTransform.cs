namespace Sonatry.Tests;

internal sealed class TestAudioInputTransform : ISessionRequestTransform
{
    public SessionRequest Transform(SessionRequest request) => request with
    {
        Tracks = request.Tracks.Select(track => track.Location == "synthetic"
            ? track with { Location = Environment.GetEnvironmentVariable("SONATRY_TEST_WAV") ?? "missing-public-fixture.wav" } : track).ToArray()
    };
}
