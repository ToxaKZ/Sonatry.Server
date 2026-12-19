using System.Text;

namespace Sonatry.LegacyImport;

internal sealed record WaveData(long Offset, long Length)
{
    internal static WaveData Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (stream.Length < 12 || Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw Invalid();
        var end = checked(8L + reader.ReadUInt32());
        if (end > stream.Length || Encoding.ASCII.GetString(reader.ReadBytes(4)) != "WAVE") throw Invalid();
        while (stream.Position + 8 <= end)
        {
            var kind = Encoding.ASCII.GetString(reader.ReadBytes(4));
            var length = reader.ReadUInt32();
            var offset = stream.Position;
            if (offset + length > end) throw Invalid();
            if (kind == "data") return new(offset, length);
            stream.Position = checked(offset + length + (length & 1));
        }
        throw Invalid();
    }

    private static ImportException Invalid() => new("invalid_audio_copy", "A copied WAV has an invalid or incomplete RIFF data chunk.");
}
