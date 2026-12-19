using Sonatry.Audio.Wav;
using Xunit;

namespace Sonatry.Tests;

public sealed class WavTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task WavStreamsOwnedFramesDownmixesAndPreservesTail(int channels)
    {
        using var wav = new TemporaryWav(channels: channels, samples: 36000);
        var frames = await ReadFramesAsync(wav.Path);
        Assert.Equal(new[] { 16000, 16000, 4000 }, frames.Select(frame => frame.Samples.Length));
        Assert.Equal(new[] { 0d, 1d, 2d }, frames.Select(frame => frame.Position.TotalSeconds));
        Assert.All(frames, frame => Assert.InRange(frame.Samples.Span[0], 0.4999f, 0.5001f));
        Assert.NotEqual(frames[0].Samples, frames[1].Samples);
        Assert.Equal(TimeSpan.FromSeconds(2.25), frames[^1].Position + TimeSpan.FromSeconds(frames[^1].Samples.Length / 16000d));
    }

    [Theory]
    [InlineData(0, 16000, 16, false)]
    [InlineData(16000, 44100, 16, false)]
    [InlineData(16000, 16000, 24, false)]
    [InlineData(16000, 16000, 16, true)]
    public async Task InvalidInputDoesNotAffectAnIndependentReader(int samples, int rate, int bits, bool truncate)
    {
        using var bad = new TemporaryWav(samples: samples, sampleRate: rate, bits: bits);
        if (truncate)
        {
            using var file = File.OpenWrite(bad.Path);
            file.SetLength(48);
        }
        using var good = new TemporaryWav(samples: 16000);
        var rejected = Assert.ThrowsAsync<SonatryException>(() => ReadFramesAsync(bad.Path));
        var valid = ReadFramesAsync(good.Path);
        await Task.WhenAll(rejected, valid);
        var error = await rejected;
        Assert.Equal(samples > 0 && (rate != 16000 || bits != 16) ? "unsupported_audio" : "invalid_audio", error.Code);
        Assert.Single(await valid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(12)]
    [InlineData(40)]
    public async Task EmptyOrCorruptHeaderIsRejected(int bytes)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(path, new byte[bytes]);
            var error = await Assert.ThrowsAsync<SonatryException>(() => ReadFramesAsync(path));
            Assert.Equal("invalid_audio", error.Code);
        }
        finally { File.Delete(path); }
    }

    private static async Task<List<AudioFrame>> ReadFramesAsync(string path)
    {
        var frames = new List<AudioFrame>();
        await foreach (var frame in new WavAudioSource().ReadAsync(Guid.NewGuid(), new("file", "wav", path), default))
            frames.Add(frame);
        return frames;
    }
}
