#nullable enable
using System;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Data;
using N_m3u8DL_RE_GUI.Services;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class NewDownloadInlineErrorTests
{
    private static void RunInSta(Action action)
    {
        Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (Exception e) when (NoteFailure(e)) { ex = e; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (ex != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
    }

    [Fact]
    public void Controls_HaveHelpTextBoundToInlineErrorTextBlock()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var urlBinding = BindingOperations.GetBinding(window.TextBox_URL, AutomationProperties.HelpTextProperty);
                Assert.NotNull(urlBinding);
                Assert.Equal("TextBlock_URLError", urlBinding.ElementName);
                Assert.Equal("Text", urlBinding.Path.Path);

                var workDirBinding = BindingOperations.GetBinding(window.TextBox_WorkDir, AutomationProperties.HelpTextProperty);
                Assert.NotNull(workDirBinding);
                Assert.Equal("TextBlock_WorkDirError", workDirBinding.ElementName);
                Assert.Equal("Text", workDirBinding.Path.Path);

                var catchupBinding = BindingOperations.GetBinding(window.TextBox_LiveCatchup, AutomationProperties.HelpTextProperty);
                Assert.NotNull(catchupBinding);
                Assert.Equal("TextBlock_LiveCatchupError", catchupBinding.ElementName);
                Assert.Equal("Text", catchupBinding.Path.Path);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void EmptyUrl_IsNeutral_ErrorIsCollapsedAndEmpty()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                window.TextBox_URL.Text = string.Empty;

                Assert.Equal(Visibility.Collapsed, window.TextBlock_URLError.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_URLError.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void InvalidUrl_ShowsInlineError_ThenValidUrlClearsIt()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // 1. Invalid URL
                window.TextBox_URL.Text = "invalid-url";
                Assert.Equal(Visibility.Visible, window.TextBlock_URLError.Visibility);
                var expectedErr = LanguageService.Default.GetString("Str_ErrorLinkInvalid");
                Assert.Equal(expectedErr, window.TextBlock_URLError.Text);

                // 2. Clear / valid URL
                window.TextBox_URL.Text = "https://example.com/playlist.m3u8";
                Assert.Equal(Visibility.Collapsed, window.TextBlock_URLError.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_URLError.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void SaveFolder_MissingOrInvalid_ShowsInlineError_ThenValidClearsIt()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // An empty folder is valid (Start uses the working folder): no message on a fresh form.
                Assert.Equal(Visibility.Collapsed, window.TextBlock_WorkDirError.Visibility);

                window.TextBox_WorkDir.Text = System.IO.Path.GetTempPath();
                Assert.Equal(Visibility.Collapsed, window.TextBlock_WorkDirError.Visibility);

                // 1. A folder that is not on disk: message at the field, warn style, not the error style
                window.TextBox_WorkDir.Text = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder-" + System.IO.Path.GetRandomFileName());
                Assert.Equal(Visibility.Visible, window.TextBlock_WorkDirError.Visibility);
                Assert.Equal(LanguageService.Default.GetString("Str_SaveFolderNotFound"), window.TextBlock_WorkDirError.Text);
                Assert.Equal("warn", window.TextBox_WorkDir.Tag);

                // 2. Invalid characters: error style
                window.TextBox_WorkDir.Text = "C:\\bad|dir?name";
                Assert.Equal(Visibility.Visible, window.TextBlock_WorkDirError.Visibility);
                Assert.Equal(LanguageService.Default.GetString("Str_ErrorSaveFolderInvalid"), window.TextBlock_WorkDirError.Text);
                Assert.Equal("invalid", window.TextBox_WorkDir.Tag);

                // 3. Valid directory clears both
                window.TextBox_WorkDir.Text = System.IO.Path.GetTempPath();
                Assert.Equal(Visibility.Collapsed, window.TextBlock_WorkDirError.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_WorkDirError.Text);
                Assert.Null(window.TextBox_WorkDir.Tag);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void LiveCatchup_Invalid_ShowsInlineError_ThenValidClearsIt()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // 1. Invalid format
                window.TextBox_LiveCatchup.Text = "not-a-timespan";
                Assert.Equal(Visibility.Visible, window.TextBlock_LiveCatchupError.Visibility);
                var catchupErr = LanguageService.Default.GetString("Str_InvalidLiveCatchupMsg");
                Assert.Equal(catchupErr, window.TextBlock_LiveCatchupError.Text);

                // 2. Valid format
                window.TextBox_LiveCatchup.Text = "00:05:00";
                Assert.Equal(Visibility.Collapsed, window.TextBlock_LiveCatchupError.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_LiveCatchupError.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AudioOnlyAndSubtitlesOnly_AreMutuallyExclusive_InBothPlaces()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // The choice is offered once, in "What to download"; the checkboxes only hold the stored flags.
                Assert.Equal(Visibility.Collapsed, window.CheckBox_AudioOnly.Visibility);
                Assert.Equal(Visibility.Collapsed, window.CheckBox_SubOnly.Visibility);

                // Options checkbox -> essentials strip
                window.CheckBox_AudioOnly.IsChecked = true;
                Assert.True(window.RadioButton_MediaModeAudioOnly.IsChecked);
                Assert.False(window.RadioButton_MediaModeSubOnly.IsChecked);

                window.CheckBox_SubOnly.IsChecked = true;
                Assert.True(window.RadioButton_MediaModeSubOnly.IsChecked);
                Assert.False(window.RadioButton_MediaModeAudioOnly.IsChecked);
                Assert.False(window.CheckBox_AudioOnly.IsChecked);

                window.CheckBox_SubOnly.IsChecked = false;
                Assert.True(window.RadioButton_MediaModeAll.IsChecked);

                // Essentials strip -> Options checkboxes. Checking the button is the whole gesture:
                // arrow keys and assistive technology check it without raising Click.
                window.RadioButton_MediaModeAudioOnly.IsChecked = true;
                Assert.True(window.CheckBox_AudioOnly.IsChecked);
                Assert.False(window.CheckBox_SubOnly.IsChecked);

                window.RadioButton_MediaModeSubOnly.IsChecked = true;
                Assert.True(window.CheckBox_SubOnly.IsChecked);
                Assert.False(window.CheckBox_AudioOnly.IsChecked);

                window.RadioButton_MediaModeAll.IsChecked = true;
                Assert.False(window.CheckBox_AudioOnly.IsChecked);
                Assert.False(window.CheckBox_SubOnly.IsChecked);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void TextBlock_ImportSummary_ClearsWhenUserTypesDifferentUrl()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // Simulate imported state
                const string importedUrl = "https://example.com/imported.m3u8";
                typeof(MainWindow).GetField("_lastImportedUrl", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, importedUrl);
                window.TextBox_URL.Text = importedUrl;
                window.TextBlock_ImportSummary.Text = "Imported 3 headers";
                window.TextBlock_ImportSummary.Visibility = Visibility.Visible;

                // Typing a different URL
                window.TextBox_URL.Text = "https://example.com/another.m3u8";

                // Import summary must be cleared and collapsed
                Assert.Equal(Visibility.Collapsed, window.TextBlock_ImportSummary.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_ImportSummary.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    // A MessageBox on this thread would block forever; time out so a regression fails.
    private static void RunInStaWithTimeout(Action action)
    {
        Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (Exception e) when (NoteFailure(e)) { ex = e; }
        }) { IsBackground = true };
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "blocked: a dialog was probably shown");
        if (ex != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
    }

    private static object? CallPrivate(MainWindow window, string name, params object?[] args) =>
        typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);

    [Fact]
    public void AnUnattendedStartProblemBecomesAFailedRowThatCanRetryTheCapture()
    {
        RunInStaWithTimeout(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                // Every slot busy (8 is the most MaxConcurrent allows): the Failed row must not
                // wait behind them as Queued with no reason.
                var scheduler = SchedulerOf(window);
                var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
                var busyJobs = new System.Collections.Generic.List<N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob>();
                for (var i = 0; i < 8; i++)
                {
                    var b = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob($"busy{i}", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task);
                    Assert.True(scheduler.Enqueue(b));
                    busyJobs.Add(b);
                }

                CallPrivate(window, "ReportStartProblem", true, "Engine not found.\n\nSet its path.", "Engine not found", MessageBoxImage.Warning, null);

                var job = Assert.Single(scheduler.Jobs, j => !busyJobs.Contains(j));
                Assert.Equal("Movie", job.DisplayName);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, job.Kind);
                // Failed at once: a full queue must not leave it waiting as Queued with no reason.
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, job.State);
                Assert.Equal("Engine not found. Set its path.", job.StatusText);
                Assert.Equal("https://cdn.example.com/a.m3u8", job.Options?.Input);
                Assert.False(string.IsNullOrWhiteSpace(job.Command));
                gate.SetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AnUnattendedStartOfAJobAlreadyRunningBecomesAFailedRowNotADialog()
    {
        // Resending the same link with no save name, or the same Abyss video, gives the same
        // job id. The scheduler refuses it, and the conflict dialog used to open for nobody.
        RunInStaWithTimeout(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
                N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob Make() => new(
                    "same-id", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Movie", (_, _) => gate.Task);

                Assert.True(scheduler.Enqueue(Make()));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";

                CallPrivate(window, "EnqueueDownloadJob", Make(), true, null);

                Assert.Equal(2, scheduler.Jobs.Count);
                Assert.Contains(scheduler.Jobs, j => j.State == N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed);
                gate.SetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    private static System.Threading.Tasks.Task StartUnattended(MainWindow window) =>
        (System.Threading.Tasks.Task)CallPrivate(window, "StartFromFormAsync", true)!;

    private static MainWindow NewCaptureWindow(string saveDir)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        System.Threading.SynchronizationContext.SetSynchronizationContext(
            new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        LanguageService.Default.SetLanguage("en-US");
        var window = new MainWindow();
        window.CheckBox_BypassCF.IsChecked = false;
        window.TextBox_Key.Text = "";
        window.TextBox_Proxy.Text = "";
        window.TextBox_VodDropParts.Text = "";
        window.TextBox_LiveCatchup.Text = "";
        window.TextBox_Headers.Text = "";
        System.IO.Directory.CreateDirectory(saveDir);
        window.TextBox_WorkDir.Text = saveDir;
        // Any existing file passes the engine check; nothing here runs it.
        window.TextBox_EXE.Text = typeof(NewDownloadInlineErrorTests).Assembly.Location;
        return window;
    }

    private static void WaitIfTask(object? result)
    {
        if (result is System.Threading.Tasks.Task task)
            Assert.True(UiThreadWait.Until(task, TimeSpan.FromSeconds(30)));
    }

    private static N_m3u8DL_RE_GUI.ViewModels.JobRowViewModel RowOf(MainWindow window, N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob job)
    {
        foreach (var item in window.ListView_Jobs.Items)
            if (item is N_m3u8DL_RE_GUI.ViewModels.JobRowViewModel row && row.Job == job)
                return row;
        throw new InvalidOperationException("no row for " + job.Id);
    }

    private static string ScratchDir() =>
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nre-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ResumeOnAnEngineNotFoundRowUsesTheEnginePathSetSince()
    {
        var dir = ScratchDir();
        var missing = System.IO.Path.Combine(dir, "missing", "N_m3u8DL-RE.exe");
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var fixedExe = window.TextBox_EXE.Text;
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                window.TextBox_EXE.Text = missing;
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";

                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);

                // The user sets the engine path the row asked for, then presses Resume.
                window.TextBox_EXE.Text = fixedExe;
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                var resumed = Assert.Single(scheduler.Jobs, j => j.Id != "busy" && j != failed);
                scheduler.Stop(resumed.Id);
                Assert.Equal(fixedExe, resumed.Options?.ExePath);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare)]
    [InlineData(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine)]
    public void AFailedCaptureRowLeavesTheFormAsTheCaptureFilledIt(N_m3u8DL_RE_GUI.Core.Jobs.JobKind kind)
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.TextBox_Headers.Text = "Referer: https://example.com/";
                window.CheckBox_BypassCF.IsChecked = kind == N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare;

                CallPrivate(window, "ReportStartProblem", true, "Some problem", "Error", MessageBoxImage.Warning, null);

                var job = Assert.Single(SchedulerOf(window).Jobs);
                Assert.Equal(kind, job.Kind);
                // The new row is selected, which loads it into the form: that must not wipe it.
                Assert.Equal("https://cdn.example.com/a.m3u8", window.TextBox_URL.Text);
                Assert.Equal("Movie", window.TextBox_Title.Text);
                Assert.Equal(dir, window.TextBox_WorkDir.Text);
                Assert.Contains("Referer: https://example.com/", window.TextBox_Headers.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AnUntitledCloudflareCaptureOfAnotherLinkIsRenamedNotFailed()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(System.IO.Path.Combine(dir, "save"));
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                // An untitled capture of another link is already saving as output.mp4.
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "cf-first", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, "output.mp4", (_, _) => gate.Task,
                    saveDir: window.TextBox_WorkDir.Text, saveName: "output.mp4")));
                window.TextBox_URL.Text = "http://127.0.0.1:9/second.m3u8";
                window.TextBox_Title.Text = "";
                window.CheckBox_BypassCF.IsChecked = true;

                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(60)));

                // Queued on a machine with curl_cffi, a "no Python" Failed row without it: either
                // way it carries the free name, never the name conflict.
                var second = Assert.Single(scheduler.Jobs, j => j.Id != "cf-first");
                scheduler.Stop(second.Id);
                Assert.Equal("output (2)", window.TextBox_Title.Text);
                Assert.StartsWith("output (2)", second.DisplayName);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    private sealed class NeverAnswers : System.Net.Http.HttpMessageHandler
    {
        protected override async System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
        {
            await System.Threading.Tasks.Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    [Fact]
    public void AnAbyssCaptureWhoseMetadataRequestTimesOutBecomesAFailedRow()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                // The request times out on its own; nobody pressed Cancel.
                typeof(MainWindow).GetField("_abyssHttpClient", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new System.Net.Http.HttpClient(new NeverAnswers()) { Timeout = TimeSpan.FromMilliseconds(300) });
                // A bare video id: the fetcher takes it as is, and no host name is needed.
                window.TextBox_URL.Text = "probe123";
                window.TextBox_Title.Text = "Probe";

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartAbyssDownloadAsync", "probe123", true)!;
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));

                var job = Assert.Single(SchedulerOf(window).Jobs);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, job.State);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeOnAFailedCaptureRowTakesTheValueFixedInTheForm()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.TextBox_Proxy.Text = "ftp://127.0.0.1:1";

                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);

                // The new row is selected and shows the capture; the user fixes the proxy it names.
                window.TextBox_Proxy.Text = "http://127.0.0.1:8080";
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                var resumed = Assert.Single(scheduler.Jobs, j => j.Id != "busy" && j != failed);
                scheduler.Stop(resumed.Id);
                Assert.Equal("http://127.0.0.1:8080", resumed.Options?.Proxy);
                Assert.Equal("https://cdn.example.com/a.m3u8", resumed.Options?.Input);
                Assert.DoesNotContain(failed, scheduler.Jobs);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AFailedCloudflareCaptureRowOffersResume()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.CheckBox_BypassCF.IsChecked = true;
                window.TextBox_Proxy.Text = "ftp://127.0.0.1:1";

                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));

                var failed = Assert.Single(SchedulerOf(window).Jobs);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, failed.Kind);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);
                // Resume on a capture that never started runs the start again from the form,
                // whatever its kind, so the user can retry once the proxy is fixed.
                Assert.True(RowOf(window, failed).CanResume);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AnAbyssCaptureRowKeepsItsFormWhenAnotherRowIsSelectedDuringTheFetch()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                var other = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "other", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Other", (_, _) => gate.Task)
                {
                    Options = new N_m3u8DL_RE_GUI.Core.DownloadOptions { Input = "https://cdn.example.com/other.m3u8", SaveName = "Other" },
                };
                CallPrivate(window, "EnqueueDownloadJob", other, false, null); // queued with its row, as the app does
                window.ListView_Jobs.SelectedItem = null;
                typeof(MainWindow).GetField("_abyssHttpClient", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new System.Net.Http.HttpClient(new NeverAnswers()) { Timeout = TimeSpan.FromMilliseconds(500) });
                // A bare video id: the fetch below is the only thing that reads it.
                window.TextBox_URL.Text = "probe123";
                window.TextBox_Title.Text = "Probe";

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartAbyssDownloadAsync", "probe123", true)!;
                // While the metadata request waits, the user opens another download.
                window.ListView_Jobs.SelectedItem = RowOf(window, other);
                Assert.Equal("Other", window.TextBox_Title.Text);
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(60)));

                var failed = Assert.Single(scheduler.Jobs, j => j != other);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);
                Assert.Equal("Probe", failed.DisplayName);
                Assert.Equal("probe123", failed.Options?.Input);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AnUnreadableCaptureLeavesAFailedRow()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var inbox = new N_m3u8DL_RE_GUI.Core.NativeBridge.CaptureInbox(System.IO.Path.Combine(dir, "inbox"));
                typeof(MainWindow).GetField("_captureInbox", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, inbox);
                inbox.Write("%%% not a capture %%%");

                CallPrivate(window, "DrainCaptureInbox");

                // The capture file is gone once read, so the row is what tells the user to send it again.
                var failed = Assert.Single(SchedulerOf(window).Jobs);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);
                Assert.Contains("could not be read", failed.StatusText);
                Assert.False(RowOf(window, failed).CanResume);

                // The row holds no capture, so opening it later keeps what the user typed since.
                window.ListView_Jobs.SelectedItem = null;
                window.TextBox_URL.Text = "https://cdn.example.com/typed.m3u8";
                window.ListView_Jobs.SelectedItem = RowOf(window, failed);
                Assert.Equal("https://cdn.example.com/typed.m3u8", window.TextBox_URL.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeKeepsTheFailedRowWhenTheRetryStartsNothingButAnotherRowArrives()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                var inbox = new N_m3u8DL_RE_GUI.Core.NativeBridge.CaptureInbox(System.IO.Path.Combine(dir, "inbox"));
                typeof(MainWindow).GetField("_captureInbox", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, inbox);
                // A capture with no link fails to start and leaves a row Resume can retry.
                window.TextBox_URL.Text = "";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);

                // The retry still has no link, so it starts nothing. Meanwhile another row
                // arrives: here an unreadable capture, drained when the retry ends.
                inbox.Write("%%% not a capture %%%");
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                Assert.Equal(2, scheduler.Jobs.Count);
                Assert.Contains(failed, scheduler.Jobs);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ASecondResumeWhileTheRetryWaitsStartsNothingMore()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // The busy job holds the only slot, so the retried job waits and never runs.
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Probe";
                window.CheckBox_BypassCF.IsChecked = true;
                window.TextBox_Proxy.Text = "ftp://127.0.0.1:1";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");

                window.TextBox_Proxy.Text = "";
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(async ct =>
                    {
                        await System.Threading.Tasks.Task.Delay(500, ct);
                        return "python-stand-in";
                    }));
                var row = RowOf(window, failed);
                var first = (System.Threading.Tasks.Task)CallPrivate(window, "ResumeJob", row)!;
                // The user clicks Resume again while the first retry looks for Python.
                var second = (System.Threading.Tasks.Task)CallPrivate(window, "ResumeJob", row)!;
                Assert.True(second.IsCompleted, "the second click started another retry");
                Assert.True(UiThreadWait.Until(first, TimeSpan.FromSeconds(30)));

                var cf = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                scheduler.Stop(cf.Id);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, cf.Kind);
                Assert.NotSame(failed, cf);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeOnARowWithNoLinkShowsTheErrorOnTheForm()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                window.TextBox_URL.Text = "";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(SchedulerOf(window).Jobs);

                // Resume is pressed on the Downloads page, where the job list is.
                window.NavigateTo(N_m3u8DL_RE_GUI.ViewModels.ShellPage.Downloads);
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                // The retry still has no link; the user must see why it started nothing.
                Assert.Equal(N_m3u8DL_RE_GUI.ViewModels.ShellPage.NewDownload, window.CurrentPage);
                Assert.Equal(Visibility.Visible, window.TextBlock_URLError.Visibility);
                Assert.Contains(failed, SchedulerOf(window).Jobs);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeOnAFailedCloudflareRowRunsCloudflareAfterALaterCaptureUntickedBypass()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // The busy job holds the only slot, so the retried job waits and never runs.
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(
                        _ => System.Threading.Tasks.Task.FromResult<string?>("python-stand-in")));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.CheckBox_BypassCF.IsChecked = true;
                window.TextBox_Proxy.Text = "ftp://127.0.0.1:1";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, failed.Kind);

                // A later, ordinary capture unticks the bypass. The user opens the failed row
                // again, fixes the proxy it names and presses Resume.
                window.CheckBox_BypassCF.IsChecked = false;
                window.ListView_Jobs.SelectedItem = null;
                window.ListView_Jobs.SelectedItem = RowOf(window, failed);
                window.TextBox_Proxy.Text = "";
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                var resumed = Assert.Single(scheduler.Jobs, j => j.Id != "busy" && j != failed);
                scheduler.Stop(resumed.Id);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, resumed.Kind);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeOnAFailedCloudflareRowKeepsItsRefererCookieAndFingerprint()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // The busy job holds the only slot, so the retried job waits and never runs.
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(
                        _ => System.Threading.Tasks.Task.FromResult<string?>("python-stand-in")));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.CheckBox_BypassCF.IsChecked = true;
                window.TextBox_CFReferer.Text = "https://example.com/page";
                window.TextBox_CFCookie.Text = "cf=1";
                window.Combo_CFImpersonate.SelectedIndex = 4; // safari17_0
                window.TextBox_Proxy.Text = "ftp://127.0.0.1:1";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");

                // A later capture brings its own Cloudflare values. The user opens the failed
                // row again, fixes the proxy it names and presses Resume.
                window.TextBox_CFReferer.Text = "https://example.com/other";
                window.TextBox_CFCookie.Text = "cf=2";
                window.Combo_CFImpersonate.SelectedIndex = 0;
                window.ListView_Jobs.SelectedItem = null;
                window.ListView_Jobs.SelectedItem = RowOf(window, failed);
                window.TextBox_Proxy.Text = "";
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                var resumed = Assert.Single(scheduler.Jobs, j => j.Id != "busy" && j != failed);
                scheduler.Stop(resumed.Id);
                Assert.Contains("https://example.com/page", resumed.Command);
                Assert.Contains("safari17_0", resumed.Command);
                Assert.Equal("cf=1", resumed.Options?.CfCookie);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    /// <summary>Records the options N_m3u8DL-RE was started with and reports success at once.</summary>
    private sealed class FinishedDownload : IDownloadService
    {
        public System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.DownloadOptions> Started { get; } = new();
        public System.Threading.Tasks.Task<bool> StartDownloadAsync(N_m3u8DL_RE_GUI.Core.DownloadOptions options,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, Action<string>? logCallback = null,
            System.Threading.CancellationToken cancellationToken = default)
        {
            Started.TrySetResult(options.Clone());
            return System.Threading.Tasks.Task.FromResult(true);
        }
        public System.Threading.Tasks.Task<bool> StartProcessAsync(string fileName, string arguments, Action<string>? logCallback = null,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(false);
        public System.Threading.Tasks.Task<int> StartProcessWithExitCodeAsync(string fileName, string arguments, Action<string>? logCallback = null,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(-1);
        public void StopDownload() { }
        public bool IsDownloading => false;
    }

    [Fact]
    public void ACloudflareProxyRunKeepsTheRowsOwnLinkHeadersAndProxy()
    {
        var dir = ScratchDir();
        System.IO.Directory.CreateDirectory(dir);
        // Stands in for Python: prints the proxy handshake, then waits for stdin to close.
        var fakePython = System.IO.Path.Combine(dir, "fake-python.cmd");
        System.IO.File.WriteAllText(fakePython, "@echo PROXY_READY http://127.0.0.1:9/u/tok/http/host/manifest.m3u8\r\n@set /p _=\r\n");
        string? jobId = null;
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var download = new FinishedDownload();
                typeof(MainWindow).GetField("_downloadServiceFactory", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<IDownloadService>(() => download));
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(
                        _ => System.Threading.Tasks.Task.FromResult<string?>(fakePython)));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Probe";
                window.TextBox_Headers.Text = "X-Probe: 1";
                window.TextBox_Proxy.Text = "http://127.0.0.1:8080";
                window.CheckBox_BypassCF.IsChecked = true;
                window.Combo_CFEngine.SelectedIndex = 2; // proxy

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartCloudflareDownloadAsync", true)!;
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));
                var cf = Assert.Single(SchedulerOf(window).Jobs);
                jobId = cf.Id;
                Assert.True(UiThreadWait.Until(download.Started.Task, TimeSpan.FromSeconds(30)));
                // The engine talks to the local proxy, as it must.
                Assert.StartsWith("http://127.0.0.1:9/", download.Started.Task.Result.Input);

                // The row still describes the download the user started.
                Assert.Equal("https://cdn.example.com/a.m3u8", cf.Options?.Input);
                Assert.Equal("X-Probe: 1", cf.Options?.Headers);
                Assert.Equal("http://127.0.0.1:8080", cf.Options?.Proxy);
            }
            finally
            {
                CloseForGood(window);
                // The run records a resume entry in the real store; it must not outlive the test.
                if (jobId != null) ResumeJobStore.Default.Complete(jobId: jobId);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData("button", "curl 'https://cdn.example.com/b.m3u8' -H 'Referer: https://example.com/other' -H 'Cookie: cf=2'")]
    [InlineData("button", "B1,https://cdn.example.com/b1.m3u8\nB2,https://cdn.example.com/b2.m3u8")]
    [InlineData("ctrl-v", "B1,https://cdn.example.com/b1.m3u8\nB2,https://cdn.example.com/b2.m3u8")]
    [InlineData("drop", "B1,https://cdn.example.com/b1.m3u8\nB2,https://cdn.example.com/b2.m3u8")]
    public void ResumeOnAFailedCloudflareRowStillSelectedRunsTheRowNotALaterPaste(string how, string pasted)
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // The busy job holds the only slot, so the retried job waits and never runs.
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                // The first start fails because Python is missing; the user installs it before Resume.
                // That fix lives outside the form, so Resume loading the row cannot undo it.
                var pythonInstalled = false;
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(
                        _ => System.Threading.Tasks.Task.FromResult<string?>(pythonInstalled ? "python-stand-in" : null)));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Movie";
                window.CheckBox_BypassCF.IsChecked = true;
                window.TextBox_CFReferer.Text = "https://example.com/page";
                window.TextBox_CFCookie.Text = "cf=1";
                window.Combo_CFImpersonate.SelectedIndex = 4; // safari17_0
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                Assert.Same(RowOf(window, failed), window.ListView_Jobs.SelectedItem);

                // The user pastes another download into the form while the failed row is still
                // selected, installs Python and presses Resume on the failed row.
                if (how == "button")
                    Assert.True(window.ApplyCapturePayload(pasted));
                else if (how == "ctrl-v")
                    CallPrivate(window, "TextBox_URL_Pasting", window.TextBox_URL,
                        new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, pasted), false, DataFormats.UnicodeText));
                else
                {
                    var list = System.IO.Path.Combine(dir, "list.txt");
                    System.IO.File.WriteAllText(list, pasted);
                    Assert.True(window.HandleDroppedPath(list));
                }
                pythonInstalled = true;
                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, failed)));

                var resumed = Assert.Single(scheduler.Jobs, j => j.Id != "busy" && j != failed);
                scheduler.Stop(resumed.Id);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, resumed.Kind);
                Assert.Equal("https://cdn.example.com/a.m3u8", resumed.Options?.Input);
                Assert.Equal("https://example.com/page", resumed.Options?.CfReferer);
                Assert.Equal("cf=1", resumed.Options?.CfCookie);
                Assert.Contains("safari17_0", resumed.Command);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    /// <summary>Starts N_m3u8DL-RE and reports a failure at once, so the resume record stays.</summary>
    private sealed class FailedDownload : IDownloadService
    {
        public System.Threading.Tasks.TaskCompletionSource<bool> Started { get; } = new();
        public async System.Threading.Tasks.Task<bool> StartDownloadAsync(N_m3u8DL_RE_GUI.Core.DownloadOptions options,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, Action<string>? logCallback = null,
            System.Threading.CancellationToken cancellationToken = default)
        {
            Started.TrySetResult(true);
            // The engine reports 100% and only then merges, so a failed merge ends like this.
            progressCallback?.Report(100);
            await System.Threading.Tasks.Task.Delay(300, cancellationToken);
            return false;
        }
        public System.Threading.Tasks.Task<bool> StartProcessAsync(string fileName, string arguments, Action<string>? logCallback = null,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(false);
        public System.Threading.Tasks.Task<int> StartProcessWithExitCodeAsync(string fileName, string arguments, Action<string>? logCallback = null,
            IProgress<N_m3u8DL_RE_GUI.Core.Jobs.DownloadProgress>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(-1);
        public void StopDownload() { }
        public bool IsDownloading => false;
    }

    [Fact]
    public void AFailedCloudflareProxyRunRecordsTheRowsHostForResume()
    {
        var dir = ScratchDir();
        System.IO.Directory.CreateDirectory(dir);
        // Stands in for Python: prints the proxy handshake, then waits for stdin to close.
        var fakePython = System.IO.Path.Combine(dir, "fake-python.cmd");
        System.IO.File.WriteAllText(fakePython, "@echo PROXY_READY http://127.0.0.1:9/u/tok/http/host/manifest.m3u8\r\n@set /p _=\r\n");
        string? jobId = null;
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var download = new FailedDownload();
                typeof(MainWindow).GetField("_downloadServiceFactory", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<IDownloadService>(() => download));
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(
                        _ => System.Threading.Tasks.Task.FromResult<string?>(fakePython)));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "ProbeFail";
                window.CheckBox_BypassCF.IsChecked = true;
                window.Combo_CFEngine.SelectedIndex = 2; // proxy

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartCloudflareDownloadAsync", true)!;
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));
                jobId = Assert.Single(SchedulerOf(window).Jobs).Id;
                Assert.True(UiThreadWait.Until(download.Started.Task, TimeSpan.FromSeconds(30)));
                Assert.True(UiThreadWait.Until(SchedulerOf(window).WaitIdleAsync(), TimeSpan.FromSeconds(30)));

                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, Assert.Single(SchedulerOf(window).Jobs).State);

                // The resume banner names this host; the loopback proxy means nothing to the user.
                var record = System.IO.File.ReadAllText(ResumeJobStore.Default.GetJobFilePath(jobId));
                Assert.Contains("\"SourceHost\": \"cdn.example.com\"", record);
            }
            finally
            {
                CloseForGood(window);
                // The run records a resume entry in the real store; it must not outlive the test.
                if (jobId != null) ResumeJobStore.Default.Complete(jobId: jobId);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    /// <summary>The real batch service, but the build starts late and the script is kept, not saved.</summary>
    private sealed class SlowBatch : IBatchScriptService
    {
        private readonly BatchScriptService _real = new();
        public string? Script { get; private set; }
        public bool IsBatchInput(string inputPath) => _real.IsBatchInput(inputPath);
        public async System.Threading.Tasks.Task<BatchScriptBuildResult> BuildScriptAsync(string inputPath, string exePath,
            Func<string, System.Threading.Tasks.Task<string>> resolveTitleAsync, Func<string, string, string> buildArgsForInput,
            System.Threading.CancellationToken cancellationToken = default)
        {
            await System.Threading.Tasks.Task.Delay(500, cancellationToken);
            return await _real.BuildScriptAsync(inputPath, exePath, resolveTitleAsync, buildArgsForInput, cancellationToken);
        }
        public void SaveScript(string filePath, string content) => Script = content;
    }

    [Fact]
    public void ABatchStartBuildsItsJobAndScriptFromTheFormItReadBeforeTheBuild()
    {
        var dir = ScratchDir();
        var batchDir = System.IO.Path.Combine(dir, "batch-out");
        var otherDir = System.IO.Path.Combine(dir, "other-out");
        System.IO.Directory.CreateDirectory(batchDir);
        System.IO.Directory.CreateDirectory(otherDir);
        var list = System.IO.Path.Combine(dir, "probe-list.txt");
        System.IO.File.WriteAllText(list, "Alpha,https://cdn.example.com/a.m3u8\nBeta,https://cdn.example.com/b.m3u8\n");
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(batchDir);
                var scheduler = SchedulerOf(window);
                // The other download holds the only slot, so the batch script never runs.
                scheduler.MaxConcurrent = 1;
                var other = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "other", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Other", (_, _) => gate.Task)
                {
                    Options = new N_m3u8DL_RE_GUI.Core.DownloadOptions { Input = "https://cdn.example.com/other.m3u8", SaveName = "Other", SaveDir = otherDir },
                };
                CallPrivate(window, "EnqueueDownloadJob", other, false, null);
                window.ListView_Jobs.SelectedItem = null;
                var batchService = new SlowBatch();
                typeof(MainWindow).GetField("_batchScriptService", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, batchService);
                window.TextBox_URL.Text = list;
                window.TextBox_Title.Text = "";
                window.TextBox_WorkDir.Text = batchDir;

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartFromFormAsync", true)!;
                // While the script builds, the user opens the other download.
                window.ListView_Jobs.SelectedItem = RowOf(window, other);
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));

                var batch = Assert.Single(scheduler.Jobs, j => j != other);
                scheduler.Stop(batch.Id);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Batch, batch.Kind);
                Assert.Equal("probe-list.txt", batch.DisplayName);
                Assert.Equal(batchDir, batch.SaveDir);
                // Each line saves under its own title, into the folder the start read.
                var lines = batchService.Script!.Split('\n');
                var a = Assert.Single(lines, l => l.Contains("a.m3u8"));
                var b = Assert.Single(lines, l => l.Contains("b.m3u8"));
                Assert.Contains("Alpha", a);
                Assert.Contains("Beta", b);
                Assert.Contains("batch-out", a);
                Assert.DoesNotContain("other-out", batchService.Script);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    /// <summary>Answers the metadata request, late enough for the test to act while it waits.</summary>
    private sealed class SlowAbyssPage(string html) : System.Net.Http.HttpMessageHandler
    {
        protected override async System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
        {
            await System.Threading.Tasks.Task.Delay(500, cancellationToken);
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(html) };
        }
    }

    /// <summary>A page that carries metadata for one 720p source, encrypted as the fetcher expects.</summary>
    private static string AbyssPage(string slug)
    {
        const string payload = "{\"mp4\":{\"domains\":[\"cdn.example.com\"],\"sources\":[{\"label\":\"720p\",\"size\":1000,\"res_id\":1,\"status\":true}]}}";
        var key = N_m3u8DL_RE_GUI.Core.Abyss.AbyssCrypto.DeriveKey($"1:{slug}:2");
        var cipher = N_m3u8DL_RE_GUI.Core.Abyss.AbyssCrypto.EncryptAesCtr(payload, key);
        var media = new string(System.Array.ConvertAll(cipher, b => (char)b));
        var datas = System.Text.Json.JsonSerializer.Serialize(new { slug, md5_id = 2, user_id = 1, media });
        var encoded = Convert.ToBase64String(System.Text.Encoding.Latin1.GetBytes(datas));
        return $"<script>const datas = \"{encoded}\";</script>";
    }

    [Fact]
    public void AnAbyssNameConflictFoundAfterTheFetchRecordsTheCaptureNotTheRowOpenedMeanwhile()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // Another download already saves Probe.mp4 in the same folder.
                var other = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "other", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Other", (_, _) => gate.Task,
                    saveDir: window.TextBox_WorkDir.Text, saveName: "Probe.mp4")
                {
                    Options = new N_m3u8DL_RE_GUI.Core.DownloadOptions { Input = "https://cdn.example.com/other.m3u8", SaveName = "Other", SaveDir = dir },
                };
                CallPrivate(window, "EnqueueDownloadJob", other, false, null);
                window.ListView_Jobs.SelectedItem = null;
                typeof(MainWindow).GetField("_abyssHttpClient", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new System.Net.Http.HttpClient(new SlowAbyssPage(AbyssPage("probe123"))));
                window.TextBox_URL.Text = "probe123";
                window.TextBox_Title.Text = "Probe";

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartAbyssDownloadAsync", "probe123", true)!;
                // While the metadata request waits, the user opens the other download.
                window.ListView_Jobs.SelectedItem = RowOf(window, other);
                Assert.Equal("Other", window.TextBox_Title.Text);
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));

                // The name conflict only shows once the metadata is in; the row still records this capture.
                var failed = Assert.Single(scheduler.Jobs, j => j != other);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobState.Failed, failed.State);
                Assert.Contains("already using", failed.StatusText);
                Assert.Equal("Probe", failed.DisplayName);
                Assert.Equal("probe123", failed.Options?.Input);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ACloudflareCaptureQueuesItsOwnLinkWhenAnotherRowIsOpenedDuringThePythonLookup()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                // The other download holds the only slot, so the capture's job waits and never runs.
                scheduler.MaxConcurrent = 1;
                var other = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "other", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Other", (_, _) => gate.Task)
                {
                    Options = new N_m3u8DL_RE_GUI.Core.DownloadOptions { Input = "https://cdn.example.com/other.m3u8", SaveName = "Other", SaveDir = dir },
                };
                CallPrivate(window, "EnqueueDownloadJob", other, false, null);
                window.ListView_Jobs.SelectedItem = null;
                typeof(MainWindow).GetField("_findCurlCffiPython", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, new Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<string?>>(async ct =>
                    {
                        await System.Threading.Tasks.Task.Delay(500, ct);
                        return "python-stand-in";
                    }));
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                window.TextBox_Title.Text = "Probe";
                window.CheckBox_BypassCF.IsChecked = true;

                var start = (System.Threading.Tasks.Task)CallPrivate(window, "StartCloudflareDownloadAsync", true)!;
                // While the Python lookup runs, the user opens the other download.
                window.ListView_Jobs.SelectedItem = RowOf(window, other);
                Assert.Equal("Other", window.TextBox_Title.Text);
                Assert.True(UiThreadWait.Until(start, TimeSpan.FromSeconds(30)));

                var cf = Assert.Single(scheduler.Jobs, j => j != other);
                scheduler.Stop(cf.Id);
                Assert.Equal(N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Cloudflare, cf.Kind);
                Assert.Equal("Probe.mp4", cf.DisplayName);
                Assert.Equal("https://cdn.example.com/a.m3u8", cf.Options?.Input);
                Assert.Contains("cdn.example.com/a.m3u8", cf.Command);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ResumeOnAFailedCaptureKeepsItsTrackChoiceAfterALaterCapture()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                window.TextBox_EXE.Text = System.IO.Path.Combine(dir, "missing.exe");
                Assert.True(window.ApplyCapturePayload("curl 'https://cdn.example.com/a.m3u8'\n# nre-save-name: A\n# nre-select-video: res=1080*:for=best\n# nre-select-audio: lang=th:for=best"));
                window.CheckBox_Del.IsChecked = true;
                Assert.Equal("res=1080*:for=best", window.TextBox_SelectVideo.Text);
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var failed = Assert.Single(SchedulerOf(window).Jobs);

                Assert.True(window.ApplyCapturePayload("curl 'https://cdn.example.com/b.m3u8'\n# nre-save-name: B\n# nre-select-video: res=480*:for=best"));
                window.CheckBox_Del.IsChecked = false;
                window.ListView_Jobs.SelectedItem = RowOf(window, failed);

                Assert.Equal("res=1080*:for=best", window.TextBox_SelectVideo.Text);
                Assert.Equal("lang=th:for=best", window.TextBox_SelectAudio.Text);
                Assert.True(window.CheckBox_Del.IsChecked);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("my-temp")]
    public void TheNextDownloadDoesNotRunInThePreviousJobsTempFolder(string typedTmp)
    {
        var dir = ScratchDir();
        var typed = typedTmp.Length == 0 ? "" : System.IO.Path.Combine(dir, typedTmp);
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                window.TextBox_TmpDir.Text = typed;
                foreach (var name in new[] { "One", "Two" })
                {
                    window.TextBox_URL.Text = $"https://cdn.example.com/{name}.m3u8";
                    window.TextBox_Title.Text = name;
                    Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                }
                var two = Assert.Single(scheduler.Jobs, j => j.SaveName == "Two");
                // A folder the user typed is a setting and stays; one made for job One does not.
                if (typed.Length > 0) Assert.Equal(typed, two.TmpDir);
                else Assert.StartsWith(System.IO.Path.Combine(dir, ".nre-tmp", "Two"), two.TmpDir);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

    [Fact]
    public void ResumeOfARowWhoseNameIsInUseIsRefused()
    {
        var dir = ScratchDir();
        var dialogs = 0;
        using var done = new System.Threading.CancellationTokenSource();
        var closer = System.Threading.Tasks.Task.Run(async () =>
        {
            while (!done.IsCancellationRequested)
            {
                var dialog = FindWindow("#32770", LanguageService.Default.GetString("Str_JobNameConflictTitle"));
                if (dialog != IntPtr.Zero) { dialogs++; PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero); }
                await System.Threading.Tasks.Task.Delay(100);
            }
        });
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            var gate = new System.Threading.Tasks.TaskCompletionSource<N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome>();
            try
            {
                window = NewCaptureWindow(dir);
                var scheduler = SchedulerOf(window);
                scheduler.MaxConcurrent = 1;
                Assert.True(scheduler.Enqueue(new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob(
                    "busy", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "Busy", (_, _) => gate.Task)));
                window.TextBox_Title.Text = "Movie";
                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                var first = Assert.Single(scheduler.Jobs, j => j.Id != "busy");
                scheduler.Stop(first.Id);
                window.TextBox_Title.Text = "Movie";
                window.TextBox_URL.Text = "https://cdn.example.com/b.m3u8";
                Assert.True(UiThreadWait.Until(StartUnattended(window), TimeSpan.FromSeconds(30)));
                Assert.Equal(3, System.Linq.Enumerable.Count(scheduler.Jobs));

                WaitIfTask(CallPrivate(window, "ResumeJob", RowOf(window, first)));

                // Both would write Movie into the same folder.
                Assert.Single(scheduler.Jobs, j => j.SaveName == "Movie" && j.State == N_m3u8DL_RE_GUI.Core.Jobs.JobState.Queued);
                Assert.True(dialogs > 0);
            }
            finally
            {
                gate.TrySetResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded);
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
        done.Cancel();
        closer.Wait();
    }

    [Fact]
    public void ABatchListWithoutHeadersDoesNotGetTheLastCapturesCookie()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                const string list = "B1,https://other.example.com/b1.m3u8\nB2,https://other.example.com/b2.m3u8";
                Assert.True(window.ApplyCapturePayload("curl 'https://cdn.example.com/a.m3u8' -H 'Cookie: session=1'"));
                Assert.Contains("session=1", window.TextBox_Headers.Text);
                Assert.True(window.ApplyCapturePayload(list));
                Assert.DoesNotContain("session=1", window.TextBox_Headers.Text);

                // Headers the user typed are for the list.
                window.TextBox_Headers.Text = "X-Mine: 1";
                Assert.True(window.ApplyCapturePayload(list));
                Assert.Equal("X-Mine: 1", window.TextBox_Headers.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ClearingTheLogOfARunningJobDoesNotBringTheOldLinesBack()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var job = new N_m3u8DL_RE_GUI.Core.Jobs.DownloadJob("j", N_m3u8DL_RE_GUI.Core.Jobs.JobKind.Engine, "J",
                    (_, _) => System.Threading.Tasks.Task.FromResult(N_m3u8DL_RE_GUI.Core.Jobs.JobOutcome.Succeeded));
                job.AppendLog("old line");
                Assert.True((bool)CallPrivate(window, "EnqueueDownloadJob", job, false, null)!);
                Assert.Contains("old line", window.TextBox_Log.GetText());

                CallPrivate(window, "Button_ClearOutput_Click", window, new RoutedEventArgs());
                job.AppendLog("new line");
                CallPrivate(window, "SyncSelectedLog", job);

                Assert.Contains("new line", window.TextBox_Log.GetText());
                Assert.DoesNotContain("old line", window.TextBox_Log.GetText());
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void ALockedBatchFileInTheLinkBoxDoesNotThrow()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                var list = System.IO.Path.Combine(dir, "locked.txt");
                using var locked = new System.IO.FileStream(list, System.IO.FileMode.Create, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
                window.TextBox_URL.Text = list;
                Assert.Equal(Visibility.Collapsed, window.TextBlock_ImportSummary.Visibility);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void APasteThatIsNoCaptureSaysSoOnTheFormUntilTheLinkChanges()
    {
        var dir = ScratchDir();
        RunInStaWithTimeout(() =>
        {
            MainWindow? window = null;
            try
            {
                window = NewCaptureWindow(dir);
                Assert.False(window.ApplyCapturePayload("just some text"));
                Assert.Equal(Visibility.Visible, window.TextBlock_FormProblem.Visibility);
                Assert.Equal(LanguageService.Default.GetString("Str_StatusClipboardNoCapture"), window.TextBlock_FormProblem.Text);

                window.TextBox_URL.Text = "https://cdn.example.com/a.m3u8";
                Assert.Equal(Visibility.Collapsed, window.TextBlock_FormProblem.Visibility);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }
}
