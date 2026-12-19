using System.Collections.Concurrent;






namespace Sonatry.Tests;

public sealed class SourceControl
{
    public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource BothStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ConcurrentDictionary<Guid, ScopeMarker> Scopes { get; } = new();
}
