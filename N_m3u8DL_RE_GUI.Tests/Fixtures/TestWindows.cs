using System;
using System.Reflection;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Fixtures;

public static class TestWindows
{
    [ThreadStatic] private static Exception? s_testFailure;

    /// <summary>
    /// Exception filter for the STA runners. A filter runs before the test's finally, so
    /// CloseForGood learns the test has already failed and keeps that failure.
    /// </summary>
    public static bool NoteFailure(Exception e)
    {
        s_testFailure = e;
        return true;
    }

    public static N_m3u8DL_RE_GUI.Core.Jobs.JobScheduler SchedulerOf(MainWindow window) =>
        (N_m3u8DL_RE_GUI.Core.Jobs.JobScheduler)typeof(MainWindow)
            .GetField("_jobScheduler", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    /// <summary>
    /// Closes a test MainWindow once its jobs have ended, and checks that it really closed.
    /// With a job still active, Close opens the close prompt, which throws on a window never
    /// shown. A swallowed throw left the window subscribed to the static LanguageChanged, and
    /// every later SetLanguage on another test's thread failed with "a different thread owns
    /// it" (about 50 tests in one burst).
    /// </summary>
    public static void CloseForGood(MainWindow? window)
    {
        var testFailure = s_testFailure;
        s_testFailure = null;
        if (window == null) return;
        try
        {
            CloseAndCheck(window);
        }
        catch (Exception cleanup) when (testFailure != null)
        {
            // Thrown from the test's finally, this would replace the test's own failure.
            throw new AggregateException("The test failed, then its window did not close cleanly.", testFailure, cleanup);
        }
    }

    private static void CloseAndCheck(MainWindow window)
    {
        var scheduler = SchedulerOf(window);
        foreach (var job in scheduler.Jobs)
            scheduler.Stop(job.Id);
        Assert.True(UiThreadWait.Until(
            System.Threading.Tasks.Task.Run(async () =>
            {
                while (scheduler.HasActiveJobs) await System.Threading.Tasks.Task.Delay(20);
            }),
            TimeSpan.FromSeconds(10)), "jobs still active, so Close would open the close prompt");
        // A job that ran leaves its record in the real app's folder, and the app would offer to resume it.
        foreach (var job in scheduler.Jobs)
        {
            // Delete throws when the folder is missing, as on a computer that never ran the app.
            var record = ResumeJobStore.Default.GetJobFilePath(job.Id);
            if (System.IO.File.Exists(record)) System.IO.File.Delete(record);
        }
        window.Close();
        var handlers = (Delegate?)typeof(LanguageService).GetField("LanguageChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(LanguageService.Default);
        Assert.False(Array.Exists(handlers?.GetInvocationList() ?? Array.Empty<Delegate>(), d => ReferenceEquals(d.Target, window)),
            "the closed window is still subscribed to LanguageService.LanguageChanged");
    }
}
