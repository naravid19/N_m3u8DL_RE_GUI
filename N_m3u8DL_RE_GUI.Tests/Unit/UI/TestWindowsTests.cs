#nullable enable
using System;
using System.Reflection;
using N_m3u8DL_RE_GUI.Services;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class TestWindowsTests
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
    public void ACleanupFailureKeepsTheTestsOwnFailure()
    {
        var languageChanged = typeof(LanguageService).GetEvent("LanguageChanged")!;
        Delegate? leftOver = null;
        var error = Record.Exception(() => RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                // A second subscription Close does not remove, so the cleanup check fails.
                leftOver = Delegate.CreateDelegate(languageChanged.EventHandlerType!, window, "OnLanguageChanged");
                languageChanged.AddEventHandler(LanguageService.Default, leftOver);
                throw new InvalidOperationException("the test's own failure");
            }
            finally
            {
                CloseForGood(window);
            }
        }));
        if (leftOver != null) languageChanged.RemoveEventHandler(LanguageService.Default, leftOver);

        Assert.NotNull(error);
        Assert.Contains("the test's own failure", error.ToString());
        Assert.Contains("LanguageChanged", error.ToString());
    }
}
