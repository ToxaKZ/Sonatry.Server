using Sonatry.Audio.Wav;
using Xunit;

namespace Sonatry.Tests;

public sealed class WavExcerptTests
{
    [Fact]
    public async Task ExcerptsAreBoundedAndHaveStableAudioHashes()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav(channels: 2, samples: 48000);
        var first = await WavExcerpt.CreateAsync(wav.Path, Path.Combine(directory.Path, "first.wav"), .25, 1.5);
        var second = await WavExcerpt.CreateAsync(wav.Path, Path.Combine(directory.Path, "second.wav"), .25, 1.5);
        Assert.Equal(1.5, first.DurationSeconds);
        Assert.Equal(.25, first.StartSeconds);
        Assert.Equal(first.AudioHash, second.AudioHash);
        Assert.Equal(44 + 24000 * sizeof(short), new FileInfo(Path.Combine(directory.Path, "first.wav")).Length);
        var tail = await WavExcerpt.CreateAsync(wav.Path, Path.Combine(directory.Path, "tail.wav"), 2.5, 1);
        Assert.Equal(.5, tail.DurationSeconds);
    }

    [Fact]
    public async Task AnIntervalPastTheEndHasAnExplicitError()
    {
        using var directory = new TemporaryDirectory();
        using var wav = new TemporaryWav();
        var error = await Assert.ThrowsAsync<SonatryException>(() =>
            WavExcerpt.CreateAsync(wav.Path, Path.Combine(directory.Path, "empty.wav"), 2, 1));
        Assert.Equal("preview_audio_empty", error.Code);
    }
}
