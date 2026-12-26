#nullable enable
using System.Text.RegularExpressions;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

/// <summary>
/// Guards what has to happen when the main window closes.
/// <para>
/// <c>Window_Closing</c> needs a live WPF window and an STA pump, so it cannot be
/// driven from a unit test. This reads the source instead — the same approach
/// <see cref="DurableWriteGuardTests"/> already uses for code it cannot execute.
/// It is a weaker check than running the code, but it fails loudly if either call
/// is removed, which is exactly how these regressed in the first place.
/// </para>
/// </summary>
public class ShutdownGuardTests
{
    [Fact]
    public void ClosingTheWindowStopsWorkThatOutlivesIt()
    {
        // A download runs as a separate process (N_m3u8DL-RE, python, ffmpeg). There is
        // no Job Object tying it to this app, and DownloadService is not IDisposable, so
        // disposing the DI container on exit does not reach it either. Unless the close
        // path explicitly stops the run, those processes keep going after the window is
        // gone -- still writing files, with no UI left to stop them.
        var body = ClosingBody();

        Assert.Contains("StopAll()", body);
        Assert.Matches(@"_activeOperationCts\?\.Cancel\(\)", body);
    }

    [Fact]
    public void ClosingTheWindowNeverBlocksTheUiThreadOnTheStoppingJobs()
    {
        // Job cleanup continues on the dispatcher. Blocking it with GetResult() starves that
        // cleanup, so the window closes before the engine process tree is killed.
        var body = ClosingBody();

        Assert.DoesNotMatch(@"\.GetAwaiter\(\)\s*\.GetResult\(\)", body);
        Assert.Contains("UiThreadWait.Until(", body);
    }

    [Fact]
    public void ClosingTheWindowDoesNotDiscardASaveFailure()
    {
        // IConfigService.Save returns bool precisely so a failed write is not silent.
        // Ignoring it here loses every setting and secret with the window already gone.
        var body = ClosingBody();

        // (?m) so ^ anchors to each line, not just the start of the extracted body.
        Assert.DoesNotMatch(@"(?m)^\s*_configService\.Save\(", body);
    }

    [Fact]
    public void ClosingTheWindowChecksActiveJobsBeforeUnsubscribingLanguage()
    {
        // Unsubscribing LanguageChanged before confirmation would mean that if the user
        // chooses 'Keep open', the window stays alive but future language switching is permanently broken.
        var body = ClosingBody();
        var confirmIndex = body.IndexOf("HasActiveJobs", System.StringComparison.Ordinal);
        var unsubIndex = body.IndexOf("LanguageChanged -=", System.StringComparison.Ordinal);

        Assert.True(confirmIndex >= 0, "Window_Closing must check HasActiveJobs");
        Assert.True(unsubIndex >= 0, "Window_Closing must unsubscribe LanguageChanged");
        Assert.True(confirmIndex < unsubIndex,
            "Active jobs confirmation must run before unsubscribing LanguageChanged, so 'Keep open' leaves language switching intact");
    }

    [Fact]
    public void ClosingTheWindowOpensConfirmationWithOwnerAndGuardsReentrancy()
    {
        var body = ClosingBody();

        Assert.Contains("_isConfirmingClose", body);
        Assert.Contains("CloseConfirmationWindow(vm) { Owner = this }", body);
        Assert.Contains("dialog.ShowDialog() != true", body);
        Assert.Contains("e.Cancel = true;", body);
        Assert.Contains("!_sessionEnding", body);
    }

    [Fact]
    public void ClosingTheWindowStopsCaptureInboxAndBlocksNewJobsBeforeWaitingForIdle()
    {
        var body = ClosingBody();
        var confirmEnd = body.IndexOf("HasActiveJobs", System.StringComparison.Ordinal);
        var closingFlag = body.IndexOf("_isClosing = true;", System.StringComparison.Ordinal);
        var stopWatcher = body.IndexOf("StopWatchingCaptureInbox();", System.StringComparison.Ordinal);
        var stopAll = body.IndexOf("StopAll()", System.StringComparison.Ordinal);

        Assert.True(closingFlag > confirmEnd, "_isClosing must be set only after close confirmation succeeds");
        Assert.True(stopWatcher > confirmEnd && stopWatcher < stopAll,
            "StopWatchingCaptureInbox must run after close confirmation and before StopAll / WaitIdleAsync");

        var drainBody = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void DrainCaptureInbox(");
        var goBody = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async void Button_GO_Click(");
        var enqueueBody = ProjectSource.MethodBody("MainWindow.xaml.cs", "private bool EnqueueDownloadJob(");

        Assert.Contains("_isClosing", drainBody);
        Assert.Contains("_isClosing", goBody);
        Assert.Contains("_isClosing", enqueueBody);
    }

    private static string ClosingBody() =>
        ProjectSource.MethodBody("MainWindow.xaml.cs", "private void Window_Closing(");
}
