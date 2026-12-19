using Sonatry.Application;
using Sonatry.Core;

namespace Sonatry.Tests;

internal sealed class ThrowingCleanupObserver : ISessionObserver, IDisposable
{
    public void Validate(SessionRequest request) { }
    public Task ObserveAsync(ISessionView session, CancellationToken cancellationToken) => Task.CompletedTask;
    public void Dispose() => throw new InvalidOperationException("Synthetic plugin cleanup failure.");
}
