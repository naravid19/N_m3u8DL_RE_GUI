#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Core.Jobs;

public class JobScheduler
{
    private readonly object _lock = new();
    private readonly List<DownloadJob> _jobs = new();
    private readonly List<TaskCompletionSource<bool>> _idleWaiters = new();
    private int _maxConcurrent;

    public event Action? Changed;
    public event Action<DownloadJob>? JobChanged;

    public static int ClampConcurrencyLimit(int value) => Math.Clamp(value, 1, 8);

    public int MaxConcurrent
    {
        get
        {
            lock (_lock)
            {
                return _maxConcurrent;
            }
        }
        set
        {
            lock (_lock)
            {
                _maxConcurrent = ClampConcurrencyLimit(value);
            }
            ScheduleNext();
        }
    }

    public IReadOnlyList<DownloadJob> Jobs
    {
        get
        {
            lock (_lock)
            {
                return _jobs.ToArray();
            }
        }
    }

    public JobScheduler(int maxConcurrent = 2)
    {
        _maxConcurrent = ClampConcurrencyLimit(maxConcurrent);
    }

    /// <summary>
    /// Adds the job. Returns false, and adds nothing, while an active job already has the same Id:
    /// the Id is derived from input + name, so it also names the job's temp and resume files.
    /// A finished job with the same Id is replaced, so Stop(id) always reaches the live one.
    /// </summary>
    public bool Enqueue(DownloadJob job)
    {
        if (job == null) throw new ArgumentNullException(nameof(job));

        List<DownloadJob> replaced;
        lock (_lock)
        {
            if (_jobs.Any(j => j.Id == job.Id && IsActive(j)))
                return false;

            replaced = _jobs.Where(j => j.Id == job.Id).ToList();
            foreach (var old in replaced)
            {
                _jobs.Remove(old);
                old.Changed -= OnJobChanged;
            }
            _jobs.Add(job);
            job.Changed += OnJobChanged;
        }

        foreach (var old in replaced)
            NotifyChanged(old);
        NotifyChanged(job);
        ScheduleNext();
        return true;
    }

    /// <summary>True while a job with this Id is Queued, Running or Stopping.</summary>
    public bool HasActive(string id)
    {
        lock (_lock)
        {
            return _jobs.Any(j => j.Id == id && IsActive(j));
        }
    }

    /// <summary>True while at least one job is Queued, Running or Stopping.</summary>
    public bool HasActiveJobs
    {
        get
        {
            lock (_lock)
            {
                return _jobs.Any(IsActive);
            }
        }
    }

    /// <summary>Returns a snapshot of the active jobs (Queued, Running, or Stopping).</summary>
    public IReadOnlyList<DownloadJob> GetActiveJobs()
    {
        lock (_lock)
        {
            return _jobs.Where(IsActive).ToArray();
        }
    }

    private static bool IsActive(DownloadJob j) =>
        j.State is JobState.Queued or JobState.Running or JobState.Stopping;

    public void Stop(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;

        DownloadJob? targetJob = null;
        lock (_lock)
        {
            targetJob = _jobs.FirstOrDefault(j => j.Id == id);
        }

        if (targetJob != null)
        {
            targetJob.RequestStop();
            ScheduleNext();
        }
    }

    public void StopAll()
    {
        List<DownloadJob> copy;
        lock (_lock)
        {
            copy = _jobs.ToList();
        }

        // Queued jobs first: a running job can end inside its own cancel and free a slot,
        // which would start a queued job this loop had not reached yet.
        foreach (var job in copy.OrderBy(j => j.State == JobState.Queued ? 0 : 1))
        {
            job.RequestStop();
        }

        ScheduleNext();
    }

    public bool Remove(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;

        DownloadJob? removed = null;
        lock (_lock)
        {
            var idx = _jobs.FindIndex(j => j.Id == id);
            if (idx >= 0)
            {
                var job = _jobs[idx];
                if (job.State is JobState.Succeeded or JobState.Failed or JobState.Cancelled)
                {
                    _jobs.RemoveAt(idx);
                    job.Changed -= OnJobChanged;
                    removed = job;
                }
            }
        }

        if (removed != null)
        {
            NotifyChanged(removed);
            return true;
        }

        return false;
    }

    public Task WaitIdleAsync()
    {
        lock (_lock)
        {
            if (IsIdle())
            {
                return Task.CompletedTask;
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(tcs);
            return tcs.Task;
        }
    }

    private bool IsIdle()
    {
        return !_jobs.Any(IsActive);
    }

    private void CheckIdleWaiters()
    {
        List<TaskCompletionSource<bool>> waitersToComplete = new();
        lock (_lock)
        {
            if (IsIdle() && _idleWaiters.Count > 0)
            {
                waitersToComplete.AddRange(_idleWaiters);
                _idleWaiters.Clear();
            }
        }

        foreach (var waiter in waitersToComplete)
        {
            waiter.TrySetResult(true);
        }
    }

    private void ScheduleNext()
    {
        List<DownloadJob> jobsToStart = new();

        lock (_lock)
        {
            int runningCount = _jobs.Count(j => j.State is JobState.Running or JobState.Stopping);
            int availableSlots = _maxConcurrent - runningCount;

            if (availableSlots > 0)
            {
                foreach (var job in _jobs)
                {
                    if (jobsToStart.Count >= availableSlots)
                        break;

                    if (job.State == JobState.Queued && job.TryMarkRunning())
                    {
                        jobsToStart.Add(job);
                    }
                }
            }
        }

        foreach (var job in jobsToStart)
        {
            job.NotifyStateChanged();
            _ = RunJobAsync(job);
        }

        CheckIdleWaiters();
    }

    private async Task RunJobAsync(DownloadJob job)
    {
        try
        {
            var outcome = await job.Run(job, job.CancellationToken);
            job.CompleteRun(outcome);
        }
        catch (OperationCanceledException)
        {
            job.CompleteRun(JobOutcome.Cancelled);
        }
        catch (Exception ex)
        {
            job.AppendLog($"Error: {ex.Message}");
            job.CompleteRun(JobOutcome.Failed);
        }
        finally
        {
            ScheduleNext();
        }
    }

    private void OnJobChanged(DownloadJob job)
    {
        NotifyChanged(job);
    }

    private void NotifyChanged(DownloadJob job)
    {
        JobChanged?.Invoke(job);
        Changed?.Invoke();
    }
}
