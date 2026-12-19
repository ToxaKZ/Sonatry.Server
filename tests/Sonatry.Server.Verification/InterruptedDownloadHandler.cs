using System.Net;

namespace Sonatry.Server.Verification;

public sealed class InterruptedDownloadHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new InterruptedDownloadContent() });
}
