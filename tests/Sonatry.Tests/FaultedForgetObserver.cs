using Sonatry;
using Sonatry.Application;
using Sonatry.Core;

namespace Sonatry.Tests;

internal sealed class FaultedForgetObserver : ISessionObserver
{
    public void Validate(SessionRequest request) { }
    public Task ObserveAsync(ISessionView session, CancellationToken cancellationToken) => Task.CompletedTask;
    public void ForgetSession(Guid sessionId) => throw new InvalidOperationException("Synthetic cleanup failure");
}
