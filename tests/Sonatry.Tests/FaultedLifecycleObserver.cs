using Sonatry;
using Sonatry.Application;
using Sonatry.Core;

namespace Sonatry.Tests;

internal sealed class FaultedLifecycleObserver : ISessionObserver
{
    public void Validate(SessionRequest request) { }
    public Task ObserveAsync(ISessionView session, CancellationToken cancellationToken) => Task.FromException(new InvalidOperationException("Synthetic observer failure"));
}
