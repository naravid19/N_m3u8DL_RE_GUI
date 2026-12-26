#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

public class UiThreadWaitTests
{
    [Fact]
    public void ContinuationCapturedOnTheDispatcherRunsWhileTheUiThreadWaits()
    {
        // Shape of a download job: it awaits on the UI context and only afterwards runs the
        // cleanup (killing the engine tree). Window_Closing used to block with GetResult(),
        // so that cleanup could never run before the window was gone.
        var cleanedUp = false;
        var completedInTime = false;

        RunOnSta(() =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            async Task JobAsync()
            {
                try { await Task.Delay(100); }
                finally { cleanedUp = true; }
            }

            var job = JobAsync();
            completedInTime = UiThreadWait.Until(job, TimeSpan.FromSeconds(5));
        });

        Assert.True(completedInTime);
        Assert.True(cleanedUp);
    }

    [Fact]
    public void ReturnsFalseWhenTheTaskOutlastsTheTimeout()
    {
        var completedInTime = true;

        RunOnSta(() =>
        {
            var never = new TaskCompletionSource<bool>().Task;
            completedInTime = UiThreadWait.Until(never, TimeSpan.FromMilliseconds(150));
        });

        Assert.False(completedInTime);
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "STA thread hung");
        if (failure != null) throw new Exception("STA thread failed", failure);
    }
}
