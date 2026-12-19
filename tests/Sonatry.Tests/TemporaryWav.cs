using System.Text;







namespace Sonatry.Tests;

internal sealed class TemporaryWav : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sonatry-" + Guid.NewGuid() + ".wav");
    public TemporaryWav(int channels = 1, int samples = 16000, int sampleRate = 16000, int bits = 16)
    {
        using var output = new BinaryWriter(File.Create(Path), Encoding.ASCII);
        output.Write("RIFF"u8); output.Write(36 + samples * channels * 2);
        output.Write("WAVEfmt "u8); output.Write(16); output.Write((short)1); output.Write((short)channels);
        output.Write(sampleRate); output.Write(sampleRate * channels * 2); output.Write((short)(channels * 2)); output.Write((short)bits);
        output.Write("data"u8); output.Write(samples * channels * 2);
        for (var i = 0; i < samples * channels; i++) output.Write((short)16384);
    }
    public void Dispose() => File.Delete(Path);
}
