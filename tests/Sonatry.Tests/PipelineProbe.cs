using System.Collections.Concurrent;

namespace Sonatry.Tests;

public sealed class PipelineProbe
{
    public ConcurrentQueue<AudioFrame> Frames { get; } = new();
    public string InvalidOutputMode { get; init; } = "ownership";
}
