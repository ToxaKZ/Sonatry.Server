using System.Net;

namespace Sonatry.Server.Verification;

public sealed class InterruptedDownloadContent : HttpContent
{
    protected override bool TryComputeLength(out long length) { length = 0; return false; }
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        await stream.WriteAsync(new byte[] { 1, 2, 3, 4 });
        throw new IOException("Simulated connection loss after partial content.");
    }
}
