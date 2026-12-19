using System.Runtime.CompilerServices;





namespace Sonatry.Tests;

public sealed class ControlledSource(SourceControl control, ScopeMarker scope) : IAudioSource
{
    public async IAsyncEnumerable<AudioFrame> ReadAsync(Guid sessionId, TrackInput input,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        control.Scopes[sessionId] = scope;
        if (control.Scopes.Count == 2) control.BothStarted.TrySetResult();
        yield return new(sessionId, input.Id, 0, input.Offset, new float[16000]);
        if (input.Location == "wait") await Task.Delay(Timeout.Infinite, cancellationToken);
        else await control.Continue.Task.WaitAsync(cancellationToken);
        yield return new(sessionId, input.Id, 1, input.Offset + TimeSpan.FromSeconds(1), new float[16000]);
    }
}
