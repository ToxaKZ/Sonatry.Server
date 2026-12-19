using Sonatry.Application;
using Sonatry.Net.Host;

namespace Sonatry.Server;

public sealed class AnalysisJobs : IAsyncDisposable
{
    private readonly BackgroundJobService jobs;
    private readonly bool ownsJobs = true;
    public BackgroundJobService Shared => jobs;

    public AnalysisJobs(HostControlService control) { jobs = control.Jobs; ownsJobs = false; }

    public AnalysisJobs(ServerOptions options)
    {
        jobs = new(FileJobStore.ForConfiguration(options.ConfigurationPath), (error, id) =>
        {
            var problem = ServerErrors.Map(error, id.ToString()).Problem;
            return new(problem.Code, problem.Message, problem.CorrelationId, problem.SnapshotRequired);
        });
    }

    public bool Busy => jobs.Busy;

    public JobSnapshot Start(Guid sessionId, Func<CancellationToken, Task<DerivedArtifact>> run)
    {
        try { return jobs.Start(sessionId, "meeting-analysis", async token => (await run(token)).Id); }
        catch (SonatryException error) when (error.Code == "job_limit")
        {
            throw new ServerException(error.Code, error.Message, 409);
        }
    }

    public JobSnapshot Get(Guid id) => jobs.Get(id);
    public IReadOnlyList<JobSnapshot> List(int offset, int limit) => jobs.List(offset, limit);
    public JobSnapshot Cancel(Guid id) => jobs.Cancel(id);
    public ValueTask DisposeAsync() => ownsJobs ? jobs.DisposeAsync() : ValueTask.CompletedTask;
}
