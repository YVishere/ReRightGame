using System;
using System.Threading;
using System.Threading.Tasks;

internal sealed class AdminJobQueue
{
    private readonly object gate = new object();
    private Task lastJob = Task.CompletedTask;
    private int pendingCount;

    public int PendingCount => Volatile.Read(ref pendingCount);

    public Task<T> Enqueue<T>(Func<Task<T>> job)
    {
        if (job == null)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin job queue was given a null job.");
        lock (gate)
        {
            Interlocked.Increment(ref pendingCount);
            Task<T> queued = RunAfter(lastJob, job);
            lastJob = queued;
            return queued;
        }
    }

    private async Task<T> RunAfter<T>(Task previousJob, Func<Task<T>> job)
    {
        try
        {
            await WhenFinished(previousJob);
            return await job();
        }
        finally
        {
            Interlocked.Decrement(ref pendingCount);
        }
    }

    private static Task WhenFinished(Task previousJob)
    {
        return previousJob.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
