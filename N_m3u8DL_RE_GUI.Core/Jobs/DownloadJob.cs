#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Core.Jobs;

public class DownloadJob
{
    private readonly object _lock = new();
    private readonly List<string> _logs = new();
    private readonly CancellationTokenSource _cts = new();
    private volatile JobState _state = JobState.Queued;
    private int _logTotal;

    public string Id { get; }
    public JobKind Kind { get; }
    public string DisplayName { get; }
    public string? SaveDir { get; }
    public string? SaveName { get; }
    public string? TmpDir { get; }
    public Func<DownloadJob, CancellationToken, Task<JobOutcome>> Run { get; }
    public DownloadOptions? Options { get; set; }
    public string? Command { get; set; }
    public JobResume Resume { get; set; } = JobResume.Rebuild;

    public JobState State { get => _state; private set => _state = value; }
    public int Progress { get; private set; } = 0;
    public string? DownloadedSize { get; private set; }
    public string? TotalSize { get; private set; }
    public string? Speed { get; private set; }
    public string? TimeLeft { get; private set; }
    public string StatusText { get; private set; } = string.Empty;
    /// <summary>The message of the latest engine WARN or ERROR line, or null if none was logged.</summary>
    public string? LastProblem { get; private set; }

    public CancellationToken CancellationToken => _cts.Token;

    public event Action<DownloadJob>? Changed;

    public DownloadJob(
        string id,
        JobKind kind,
        string displayName,
        Func<DownloadJob, CancellationToken, Task<JobOutcome>> run,
        string? saveDir = null,
        string? saveName = null,
        string? tmpDir = null)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Kind = kind;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
        Run = run ?? throw new ArgumentNullException(nameof(run));
        SaveDir = saveDir;
        SaveName = saveName;
        TmpDir = tmpDir;
    }

    public void ReportProgress(DownloadProgress progress)
    {
        var clamped = Math.Clamp(progress.Percent, 0, 100);
        bool changed = false;
        lock (_lock)
        {
            if (Progress != clamped)
            {
                Progress = clamped;
                changed = true;
            }
            if (progress.DownloadedSize != null && DownloadedSize != progress.DownloadedSize)
            {
                DownloadedSize = progress.DownloadedSize;
                changed = true;
            }
            if (progress.TotalSize != null && TotalSize != progress.TotalSize)
            {
                TotalSize = progress.TotalSize;
                changed = true;
            }
            if (progress.Speed != null && Speed != progress.Speed)
            {
                Speed = progress.Speed;
                changed = true;
            }
            if (progress.TimeLeft != TimeLeft)
            {
                TimeLeft = progress.TimeLeft;
                changed = true;
            }
        }
        if (changed)
            NotifyChanged();
    }

    public void SetStatus(string status)
    {
        var normalized = status ?? string.Empty;
        bool changed = false;
        lock (_lock)
        {
            if (StatusText != normalized)
            {
                StatusText = normalized;
                changed = true;
            }
        }
        if (changed)
            NotifyChanged();
    }

    public void SetState(JobState state)
    {
        bool changed = false;
        lock (_lock)
        {
            if (_state != state)
            {
                _state = state;
                changed = true;
            }
        }
        if (changed)
            NotifyChanged();
    }

    internal bool TryMarkRunning()
    {
        lock (_lock)
        {
            if (_state != JobState.Queued)
                return false;

            _state = JobState.Running;
            return true;
        }
    }

    internal void NotifyStateChanged() => NotifyChanged();

    internal void CompleteRun(JobOutcome outcome)
    {
        bool changed = false;
        lock (_lock)
        {
            var target = (_state == JobState.Stopping || _state == JobState.Cancelled || outcome == JobOutcome.Cancelled)
                ? JobState.Cancelled
                : outcome == JobOutcome.Succeeded
                    ? JobState.Succeeded
                    : JobState.Failed;

            if (_state != target)
            {
                _state = target;
                changed = true;
            }
        }
        if (changed)
            NotifyChanged();
    }

    public void RequestStop()
    {
        bool shouldCancel = false;
        lock (_lock)
        {
            if (_state == JobState.Queued)
            {
                _state = JobState.Cancelled;
                shouldCancel = true;
            }
            else if (_state == JobState.Running)
            {
                _state = JobState.Stopping;
                shouldCancel = true;
            }
        }
        if (shouldCancel)
        {
            // Notify before cancelling so observers see Stopping before a synchronous
            // cancellation callback can finish the job.
            NotifyChanged();
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    public void AppendLog(string line)
    {
        if (line == null) return;
        var problem = LogLevelClassifier.ProblemText(line);
        bool problemChanged = false;
        lock (_lock)
        {
            _logs.Add(line);
            _logTotal++;
            if (_logs.Count > 2000)
            {
                _logs.RemoveRange(0, _logs.Count - 2000);
            }
            if (problem != null && problem != LastProblem)
            {
                LastProblem = problem;
                problemChanged = true;
            }
        }
        // Only a new problem refreshes the row: ordinary log lines arrive far too often.
        if (problemChanged)
            NotifyChanged();
    }

    public IReadOnlyList<string> GetLogs()
    {
        lock (_lock)
        {
            return _logs.ToArray();
        }
    }

    /// <summary>
    /// The lines logged after the first <paramref name="alreadySeen"/> ones, and the new running
    /// total. A viewer that keeps the total never shows a line twice, even if the capped buffer
    /// has dropped the oldest lines meanwhile.
    /// </summary>
    public IReadOnlyList<string> GetLogsSince(int alreadySeen, out int total)
    {
        lock (_lock)
        {
            total = _logTotal;
            var missing = Math.Clamp(_logTotal - Math.Max(alreadySeen, 0), 0, _logs.Count);
            return _logs.GetRange(_logs.Count - missing, missing);
        }
    }

    private void NotifyChanged()
    {
        Changed?.Invoke(this);
    }
}
