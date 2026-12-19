using System.Runtime.CompilerServices;





namespace Sonatry.Tests;

public sealed class CountingSource(BackpressureControl control) : IAudioSource
{
    public async IAsyncEnumerable<AudioFrame> ReadAsync(Guid sessionId, TrackInput input,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 0; i < 1000; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref control.FramesProduced);
            yield return new(sessionId, input.Id, i, TimeSpan.FromSeconds(i), new float[16000]);
            await Task.Yield();
        }
    }
}
