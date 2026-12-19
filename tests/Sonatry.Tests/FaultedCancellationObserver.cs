using Sonatry;
using Sonatry.Application;
using Sonatry.Core;

namespace Sonatry.Tests;

internal sealed class FaultedCancellationObserver : ISessionObserver
{
    public void Validate(SessionRequest request) { }
    public Task ObserveAsync(ISessionView session, CancellationToken cancellationToken)
    {
        cancellationToken.Register(() => throw new InvalidOperationException("Synthetic cancellation callback failure"));
        return Task.Delay(Timeout.Infinite, cancellationToken);
    }
}
