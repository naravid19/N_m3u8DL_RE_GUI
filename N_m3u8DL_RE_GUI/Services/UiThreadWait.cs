#nullable enable
using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Waits for a task from the UI thread without freezing the work that task needs the
/// UI thread for.
/// </summary>
internal static class UiThreadWait
{
    /// <summary>
    /// Blocking the UI thread on <c>GetResult()</c> deadlocks any task whose continuation
    /// was captured on the dispatcher: a download job's <c>finally</c> (which kills the
    /// engine process tree) is queued behind the very wait that is meant to let it run.
    /// This pumps the dispatcher until <paramref name="task"/> completes or
    /// <paramref name="timeout"/> elapses, so those continuations still execute.
    /// </summary>
    /// <returns><c>true</c> when the task completed before the timeout.</returns>
    public static bool Until(Task task, TimeSpan timeout)
    {
        if (task.IsCompleted) return true;

        var frame = new DispatcherFrame();
        var timeoutTask = Task.Delay(timeout);
        // Resume on the thread pool: the dispatcher is busy inside PushFrame, and the frame
        // must be released from a thread that is not waiting on it.
        _ = Task.WhenAny(task, timeoutTask).ContinueWith(
            _ => frame.Continue = false,
            TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        return task.IsCompleted;
    }
}
