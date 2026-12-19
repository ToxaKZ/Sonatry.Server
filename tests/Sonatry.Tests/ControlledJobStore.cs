namespace Sonatry.Tests;

internal sealed class ControlledJobStore(Func<int, Exception?> fail) : IJobStore
{
    private IReadOnlyDictionary<Guid, JobSnapshot> snapshots = new Dictionary<Guid, JobSnapshot>();
    private int writes;

    public IReadOnlyDictionary<Guid, JobSnapshot> Read() => snapshots;

    public void Write(IReadOnlyDictionary<Guid, JobSnapshot> jobs)
    {
        if (fail(Interlocked.Increment(ref writes)) is { } error) throw error;
        snapshots = jobs.ToDictionary();
    }
}
