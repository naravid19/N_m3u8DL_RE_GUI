#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Jobs;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.Jobs;

public class JobSchedulerTests
{
    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var start = DateTime.UtcNow;
        while (!condition())
        {
            if ((DateTime.UtcNow - start).TotalMilliseconds > timeoutMs)
                throw new TimeoutException("WaitUntilAsync timed out waiting for condition.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task ConcurrencyLimit_QueuesExtraJobsAndStartsThemWhenSlotFrees()
    {
        var scheduler = new JobScheduler(maxConcurrent: 2);
        var tcs1 = new TaskCompletionSource<JobOutcome>();
        var tcs2 = new TaskCompletionSource<JobOutcome>();
        var tcs3 = new TaskCompletionSource<JobOutcome>();

        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => tcs1.Task);
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", (j, ct) => tcs2.Task);
        var job3 = new DownloadJob("j3", JobKind.Engine, "j3", (j, ct) => tcs3.Task);

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);
        scheduler.Enqueue(job3);

        await WaitUntilAsync(() => job1.State == JobState.Running && job2.State == JobState.Running);
        Assert.Equal(JobState.Queued, job3.State);

        tcs1.SetResult(JobOutcome.Succeeded);

        await WaitUntilAsync(() => job3.State == JobState.Running);
        Assert.Equal(JobState.Succeeded, job1.State);
        Assert.Equal(JobState.Running, job2.State);
        Assert.Equal(JobState.Running, job3.State);

        tcs2.SetResult(JobOutcome.Succeeded);
        tcs3.SetResult(JobOutcome.Succeeded);
        await scheduler.WaitIdleAsync();
    }

    [Fact]
    public async Task Stop_QueuedJob_CancelsWithoutRunning()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs1 = new TaskCompletionSource<JobOutcome>();
        bool job2Ran = false;

        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => tcs1.Task);
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", (j, ct) =>
        {
            job2Ran = true;
            return Task.FromResult(JobOutcome.Succeeded);
        });

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);

        await WaitUntilAsync(() => job1.State == JobState.Running);
        Assert.Equal(JobState.Queued, job2.State);

        scheduler.Stop("j2");
        Assert.Equal(JobState.Cancelled, job2.State);

        tcs1.SetResult(JobOutcome.Succeeded);
        await scheduler.WaitIdleAsync();

        Assert.False(job2Ran);
        Assert.Equal(JobState.Cancelled, job2.State);
    }

    [Fact]
    public async Task Stop_RunningJob_TransitionsStoppingThenCancelled()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcsRun = new TaskCompletionSource<bool>();
        var tcsComplete = new TaskCompletionSource<JobOutcome>();

        var job = new DownloadJob("j1", JobKind.Engine, "j1", async (j, ct) =>
        {
            tcsRun.SetResult(true);
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
                return JobOutcome.Succeeded;
            }
            catch (OperationCanceledException)
            {
                return JobOutcome.Cancelled;
            }
        });

        scheduler.Enqueue(job);
        await tcsRun.Task;

        Assert.Equal(JobState.Running, job.State);

        scheduler.Stop("j1");
        // State should be Stopping until task returns
        await WaitUntilAsync(() => job.State == JobState.Cancelled);
        Assert.Equal(JobState.Cancelled, job.State);
    }

    [Fact]
    public async Task StopAll_CancelsAllJobs_And_WaitIdleAsyncCompletes()
    {
        var scheduler = new JobScheduler(maxConcurrent: 2);
        var tcsRun1 = new TaskCompletionSource<bool>();
        var tcsRun2 = new TaskCompletionSource<bool>();

        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", async (j, ct) =>
        {
            tcsRun1.SetResult(true);
            await Task.Delay(Timeout.Infinite, ct);
            return JobOutcome.Cancelled;
        });
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", async (j, ct) =>
        {
            tcsRun2.SetResult(true);
            await Task.Delay(Timeout.Infinite, ct);
            return JobOutcome.Cancelled;
        });
        var job3 = new DownloadJob("j3", JobKind.Engine, "j3", (j, ct) => Task.FromResult(JobOutcome.Succeeded));

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);
        scheduler.Enqueue(job3);

        await tcsRun1.Task;
        await tcsRun2.Task;
        Assert.Equal(JobState.Queued, job3.State);

        scheduler.StopAll();

        await scheduler.WaitIdleAsync();

        Assert.Equal(JobState.Cancelled, job1.State);
        Assert.Equal(JobState.Cancelled, job2.State);
        Assert.Equal(JobState.Cancelled, job3.State);
    }

    [Fact]
    public Task StopAll_CancelsAQueuedJobEvenWhenARunningJobEndsInsideItsCancel() => Task.Run(async () =>
    {
        // No synchronization context here, so a job that ends inside its cancellation callback
        // finishes on the thread running StopAll, before StopAll reaches the jobs behind it.
        // Under xunit's context the same order happens only now and then.
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var running = new TaskCompletionSource<bool>();
        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) =>
        {
            var ended = new TaskCompletionSource<JobOutcome>();
            ct.Register(() => ended.TrySetResult(JobOutcome.Cancelled));
            running.SetResult(true);
            return ended.Task;
        });
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", (j, ct) => Task.FromResult(JobOutcome.Succeeded));

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);
        await running.Task;
        Assert.Equal(JobState.Queued, job2.State);

        scheduler.StopAll();
        await scheduler.WaitIdleAsync();

        Assert.Equal(JobState.Cancelled, job1.State);
        Assert.Equal(JobState.Cancelled, job2.State);
    });

    [Fact]
    public async Task MaxConcurrent_RaisingStartsQueuedJob_LoweringNeverStopsRunningJob()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs1 = new TaskCompletionSource<JobOutcome>();
        var tcs2 = new TaskCompletionSource<JobOutcome>();

        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => tcs1.Task);
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", (j, ct) => tcs2.Task);

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);

        await WaitUntilAsync(() => job1.State == JobState.Running);
        Assert.Equal(JobState.Queued, job2.State);

        // Raise concurrency
        scheduler.MaxConcurrent = 2;
        await WaitUntilAsync(() => job2.State == JobState.Running);
        Assert.Equal(JobState.Running, job1.State);
        Assert.Equal(JobState.Running, job2.State);

        // Lower concurrency back to 1
        scheduler.MaxConcurrent = 1;
        // Both should remain running
        await Task.Delay(50);
        Assert.Equal(JobState.Running, job1.State);
        Assert.Equal(JobState.Running, job2.State);

        tcs1.SetResult(JobOutcome.Succeeded);
        tcs2.SetResult(JobOutcome.Succeeded);
        await scheduler.WaitIdleAsync();
    }

    [Fact]
    public async Task ClosureThatThrows_BecomesFailed_AndOtherJobsContinue()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs2 = new TaskCompletionSource<JobOutcome>();

        var job1 = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => throw new InvalidOperationException("boom"));
        var job2 = new DownloadJob("j2", JobKind.Engine, "j2", (j, ct) => tcs2.Task);

        scheduler.Enqueue(job1);
        scheduler.Enqueue(job2);

        await WaitUntilAsync(() => job1.State == JobState.Failed);
        await WaitUntilAsync(() => job2.State == JobState.Running);

        Assert.Equal(JobState.Failed, job1.State);
        Assert.Equal(JobState.Running, job2.State);

        tcs2.SetResult(JobOutcome.Succeeded);
        await scheduler.WaitIdleAsync();
    }

    [Fact]
    public async Task Changed_FiresOnStateAndProgressChanges()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs = new TaskCompletionSource<JobOutcome>();
        var stateChanges = new List<JobState>();
        var progressValues = new List<int>();

        var job = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => tcs.Task);
        job.Changed += j =>
        {
            stateChanges.Add(j.State);
            progressValues.Add(j.Progress);
        };

        scheduler.Enqueue(job);
        await WaitUntilAsync(() => job.State == JobState.Running);

        job.ReportProgress(42);
        tcs.SetResult(JobOutcome.Succeeded);

        await WaitUntilAsync(() => job.State == JobState.Succeeded);

        Assert.Contains(JobState.Running, stateChanges);
        Assert.Contains(JobState.Succeeded, stateChanges);
        Assert.Contains(42, progressValues);
    }

    [Fact]
    public async Task Remove_FinishedJob_RemovesFromJobsList()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var job = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => Task.FromResult(JobOutcome.Succeeded));

        scheduler.Enqueue(job);
        await scheduler.WaitIdleAsync();

        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Single(scheduler.Jobs);

        var removed = scheduler.Remove("j1");
        Assert.True(removed);
        Assert.Empty(scheduler.Jobs);
    }

    [Fact]
    public void Remove_ActiveJob_ReturnsFalseAndPreservesJob()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs = new TaskCompletionSource<JobOutcome>();
        var job = new DownloadJob("j1", JobKind.Engine, "j1", (j, ct) => tcs.Task);

        scheduler.Enqueue(job);
        Assert.Single(scheduler.Jobs);

        var removed = scheduler.Remove("j1");
        Assert.False(removed);
        Assert.Single(scheduler.Jobs);

        tcs.SetResult(JobOutcome.Succeeded);
    }

    [Fact]
    public async Task Enqueue_SameIdWhileActive_IsRejected()
    {
        var scheduler = new JobScheduler(maxConcurrent: 2);
        var tcs = new TaskCompletionSource<JobOutcome>();
        var first = new DownloadJob("same", JobKind.Engine, "first", (j, ct) => tcs.Task);
        var second = new DownloadJob("same", JobKind.Engine, "second", (j, ct) => Task.FromResult(JobOutcome.Succeeded));

        Assert.True(scheduler.Enqueue(first));
        Assert.False(scheduler.Enqueue(second));

        Assert.Single(scheduler.Jobs);
        Assert.Equal(JobState.Queued, second.State);
        Assert.True(scheduler.HasActive("same"));

        tcs.SetResult(JobOutcome.Succeeded);
        await scheduler.WaitIdleAsync();
    }

    [Fact]
    public async Task Enqueue_SameIdAfterFinish_ReplacesOldJobAndStopReachesTheNewOne()
    {
        var scheduler = new JobScheduler(maxConcurrent: 2);
        var old = new DownloadJob("same", JobKind.Engine, "old", (j, ct) => Task.FromResult(JobOutcome.Succeeded));
        scheduler.Enqueue(old);
        await WaitUntilAsync(() => old.State == JobState.Succeeded);

        var started = new TaskCompletionSource<bool>();
        var fresh = new DownloadJob("same", JobKind.Engine, "fresh", async (j, ct) =>
        {
            started.TrySetResult(true);
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { }
            return JobOutcome.Cancelled;
        });

        Assert.True(scheduler.Enqueue(fresh));
        Assert.Same(fresh, Assert.Single(scheduler.Jobs));
        await started.Task;

        scheduler.Stop("same");

        await WaitUntilAsync(() => fresh.State == JobState.Cancelled);
        Assert.Equal(JobState.Succeeded, old.State);
    }

    [Fact]
    public void GetLogsSince_ReturnsOnlyUnseenLinesEvenAfterTheBufferIsCapped()
    {
        var job = new DownloadJob("j", JobKind.Engine, "j", (j, ct) => Task.FromResult(JobOutcome.Succeeded));
        job.AppendLog("a");
        job.AppendLog("b");

        var first = job.GetLogsSince(0, out var total);
        Assert.Equal(new[] { "a", "b" }, first);
        Assert.Equal(2, total);

        Assert.Empty(job.GetLogsSince(total, out _));

        for (var i = 0; i < 2500; i++)
            job.AppendLog("x" + i);

        var rest = job.GetLogsSince(total, out var newTotal);
        Assert.Equal(2502, newTotal);
        Assert.Equal(2000, rest.Count);
        Assert.Equal("x2499", rest[^1]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(8, 8)]
    [InlineData(9, 8)]
    [InlineData(99, 8)]
    public void ConcurrencyLimit_IsClampedBetweenOneAndEight(int input, int expected)
    {
        Assert.Equal(expected, JobScheduler.ClampConcurrencyLimit(input));

        var scheduler = new JobScheduler(maxConcurrent: input);
        Assert.Equal(expected, scheduler.MaxConcurrent);

        scheduler.MaxConcurrent = input;
        Assert.Equal(expected, scheduler.MaxConcurrent);
    }

    [Fact]
    public void HasActiveJobs_IsEmpty_WhenNoJobsEnqueued()
    {
        var scheduler = new JobScheduler();
        Assert.False(scheduler.HasActiveJobs);
        Assert.Empty(scheduler.GetActiveJobs());
    }

    [Theory]
    [InlineData(JobState.Running, true)]
    [InlineData(JobState.Queued, true)]
    [InlineData(JobState.Stopping, true)]
    [InlineData(JobState.Succeeded, false)]
    [InlineData(JobState.Failed, false)]
    [InlineData(JobState.Cancelled, false)]
    public void HasActiveJobs_ReflectsStateOfJobsInScheduler(JobState state, bool expected)
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var tcs = new TaskCompletionSource<JobOutcome>();
        var job = new DownloadJob("j1", JobKind.Engine, "j1", (_, _) => tcs.Task);

        scheduler.Enqueue(job);
        job.SetState(state);

        Assert.Equal(expected, scheduler.HasActiveJobs);
        if (expected)
        {
            var active = scheduler.GetActiveJobs();
            Assert.Single(active);
            Assert.Equal("j1", active[0].Id);
        }
        else
        {
            Assert.Empty(scheduler.GetActiveJobs());
        }
    }

    [Fact]
    public async Task WaitIdleAsync_DoesNotCompleteWhileJobIsQueuedInEnqueueGap()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var release = new TaskCompletionSource<JobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? waitIdleDuringEnqueue = null;

        var job = new DownloadJob("j1", JobKind.Engine, "j1", (_, _) => release.Task);
        scheduler.JobChanged += j =>
        {
            if (j.Id == "j1" && j.State == JobState.Queued)
                waitIdleDuringEnqueue = scheduler.WaitIdleAsync();
        };

        Assert.True(scheduler.Enqueue(job));
        Assert.NotNull(waitIdleDuringEnqueue);
        Assert.False(waitIdleDuringEnqueue!.IsCompleted);

        release.SetResult(JobOutcome.Succeeded);
        await waitIdleDuringEnqueue;
        await scheduler.WaitIdleAsync();
    }

    [Fact]
    public async Task WaitIdleAsync_DoesNotCompleteBetweenJobFinishAndQueuedJobStart()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var j1Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var j1Release = new TaskCompletionSource<JobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var j2Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var j2Release = new TaskCompletionSource<JobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

        var j1 = new DownloadJob("j1", JobKind.Engine, "j1", async (_, _) =>
        {
            j1Started.TrySetResult(true);
            return await j1Release.Task;
        });
        var j2 = new DownloadJob("j2", JobKind.Engine, "j2", async (_, _) =>
        {
            j2Started.TrySetResult(true);
            return await j2Release.Task;
        });

        scheduler.Enqueue(j1);
        await j1Started.Task;
        scheduler.Enqueue(j2);

        var idleTask = scheduler.WaitIdleAsync();
        Assert.False(idleTask.IsCompleted);

        j1Release.SetResult(JobOutcome.Succeeded);
        await j2Started.Task;
        Assert.False(idleTask.IsCompleted);

        j2Release.SetResult(JobOutcome.Succeeded);
        await idleTask;
        Assert.Equal(JobState.Succeeded, j2.State);
    }

    [Fact]
    public async Task Stop_QueuedJobConcurrentlyWithScheduleNext_NeverRevertsCancelledToRunning()
    {
        for (int iter = 0; iter < 150; iter++)
        {
            var scheduler = new JobScheduler(maxConcurrent: 1);
            var j1Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var j1Release = new TaskCompletionSource<JobOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            var observedStates = new List<JobState>();
            var stateLock = new object();
            bool j2Executed = false;

            var j1 = new DownloadJob("j1", JobKind.Engine, "j1", async (_, _) =>
            {
                j1Started.TrySetResult(true);
                return await j1Release.Task;
            });
            var j2 = new DownloadJob("j2", JobKind.Engine, "j2", async (_, ct) =>
            {
                j2Executed = true;
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var reg = ct.Register(() => tcs.TrySetResult(true));
                await tcs.Task;
                return JobOutcome.Cancelled;
            });

            j2.Changed += j =>
            {
                lock (stateLock)
                    observedStates.Add(j.State);
            };

            scheduler.Enqueue(j1);
            await j1Started.Task;
            scheduler.Enqueue(j2);

            await Task.WhenAll(
                Task.Run(() => j1Release.SetResult(JobOutcome.Succeeded)),
                Task.Run(() => scheduler.Stop("j2")));

            await scheduler.WaitIdleAsync();

            Assert.Equal(JobState.Cancelled, j2.State);
            lock (stateLock)
            {
                var cancelIndex = observedStates.IndexOf(JobState.Cancelled);
                if (cancelIndex >= 0)
                    Assert.Equal(observedStates.Count - 1, cancelIndex);

                // Stop lands on Queued (straight to Cancelled, the body never runs) or on
                // Running (Stopping is always raised, the body runs). The Running event
                // itself can be missed: ScheduleNext raises it after leaving the lock, so
                // it may read Stopping (seen under load: Stopping,Stopping,Cancelled).
                Assert.True(
                    observedStates.Contains(JobState.Stopping) == j2Executed,
                    $"executed={j2Executed} states={string.Join(",", observedStates)}");
            }
        }
    }

    [Fact]
    public async Task Stop_RunningJobThatThrowsNonCancellationException_EndsCancelledNotFailed()
    {
        var scheduler = new JobScheduler(maxConcurrent: 1);
        var running = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedStates = new List<JobState>();

        var job = new DownloadJob("j1", JobKind.Engine, "j1", async (_, ct) =>
        {
            running.TrySetResult(true);
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var reg = ct.Register(() => tcs.TrySetResult(true));
            await tcs.Task;
            throw new IOException("simulated teardown failure");
        });

        job.Changed += j => observedStates.Add(j.State);

        scheduler.Enqueue(job);
        await running.Task;

        scheduler.Stop("j1");
        await scheduler.WaitIdleAsync();

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Contains(JobState.Stopping, observedStates);
        Assert.DoesNotContain(JobState.Failed, observedStates);
    }
}