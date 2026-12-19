using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Sonatry.Audio.MacOS;
using Xunit;

namespace Sonatry.Tests;

public sealed class MacOSCaptureProtocolTests
{
    [Fact]
    public void FramesPreserveTrackTimelineAndOwnSamples()
    {
        var samples = new byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(samples, 0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(samples.AsSpan(4), -0.5f);
        using var message = JsonDocument.Parse(JsonSerializer.Serialize(new { sequence = 3, positionSamples = 1600, samples = Convert.ToBase64String(samples) }));
        var session = Guid.NewGuid();
        var input = new TrackInput("microphone", "any-module-id", "device-uid", TimeSpan.FromSeconds(2));
        var frame = MacOSCaptureProtocol.ReadFrame(message.RootElement, session, input, 3, 1600);
        Array.Clear(samples);
        Assert.Equal(session, frame.SessionId);
        Assert.Equal(input.Id, frame.TrackId);
        Assert.Equal(TimeSpan.FromSeconds(2.1), frame.Position);
        Assert.Equal(new[] { 0.25f, -0.5f }, frame.Samples.ToArray());
    }

    [Theory]
    [InlineData(1, 0, "capture_discontinuity")]
    [InlineData(0, 10, "capture_discontinuity")]
    [InlineData(0, 0, "capture_protocol_error")]
    public void DroppedFramesAndNonFiniteSamplesFailExplicitly(long sequence, long position, string code)
    {
        var samples = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(samples, float.NaN);
        using var message = JsonDocument.Parse(JsonSerializer.Serialize(new { sequence, positionSamples = position, samples = Convert.ToBase64String(samples) }));
        var error = Assert.Throws<SonatryException>(() => MacOSCaptureProtocol.ReadFrame(message.RootElement, Guid.NewGuid(), new("mic", "native", "uid"), 0, 0));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task ProtocolRejectsUnboundedAndIncompleteMessages()
    {
        using var tooLong = new MemoryStream(new byte[MacOSCaptureProtocol.MaximumLineBytes + 1]);
        var bounded = await Assert.ThrowsAsync<SonatryException>(() => MacOSCaptureProtocol.ReadLineAsync(tooLong, CancellationToken.None));
        Assert.Equal("capture_protocol_error", bounded.Code);
        using var incomplete = new MemoryStream(Encoding.UTF8.GetBytes("{\"type\":\"frame\"}"));
        await Assert.ThrowsAsync<SonatryException>(() => MacOSCaptureProtocol.ReadLineAsync(incomplete, CancellationToken.None));
        using var valid = new MemoryStream(Encoding.UTF8.GetBytes("one\ntwo\n"));
        Assert.Equal("one", await MacOSCaptureProtocol.ReadLineAsync(valid, CancellationToken.None));
        Assert.Equal("two", await MacOSCaptureProtocol.ReadLineAsync(valid, CancellationToken.None));
        Assert.Null(await MacOSCaptureProtocol.ReadLineAsync(valid, CancellationToken.None));
    }

    [Fact]
    public async Task DiscoveryOfMissingHelperDoesNotAskPermissionOrStartRecording()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "not-built");
        var provider = new MacOSCaptureProvider(new("native-microphone", "microphone", path));
        var status = await provider.GetStatusAsync();
        Assert.False(status.Available);
        Assert.Empty(status.Devices);
        Assert.False(status.Permission.CanRequest);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }
}
