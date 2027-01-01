using System.Diagnostics;

namespace TechLoungeOS;

// Independent downloads can share a batch with a read-only image health check.
// Keep WinGet jobs serial and never overlap writes to a mounted image.
internal static class BuildDownloads
{
    internal sealed class Job(string name,Func<CancellationToken,Task> prepare)
    {
        internal string Name=>name;
        private volatile bool running;
        internal bool Running=>running;

        internal async Task Prepare(CancellationToken token,Action? started)
        {
            running=true;
            try{started?.Invoke();await prepare(token);}
            finally{running=false;}
        }
    }

    internal static string Status(IEnumerable<Job> jobs,int verified,int total)
    {
        string active=string.Join(" and ",jobs.Where(job=>job.Running).Select(job=>job.Name));
        string count=$"{verified} of {total} prerequisites verified";
        return active.Length==0?count:$"{count} · Preparing {active}";
    }

    internal static Task Prepare(IEnumerable<Job> jobs,Action<string> log,CancellationToken ct,int concurrency=2,Action? verified=null,Action? started=null)
    {
        if(concurrency is <1 or >2)throw new ArgumentOutOfRangeException(nameof(concurrency));
        return Parallel.ForEachAsync(jobs,new ParallelOptions{MaxDegreeOfParallelism=concurrency,CancellationToken=ct},async (job,token)=>
        {
            var elapsed=Stopwatch.StartNew();
            log("Preparing required files: "+job.Name);
            await job.Prepare(token,started);
            token.ThrowIfCancellationRequested();
            log($"Required files verified: {job.Name} ({elapsed.Elapsed.TotalSeconds:F3}s).");
            verified?.Invoke();
        });
    }
}
