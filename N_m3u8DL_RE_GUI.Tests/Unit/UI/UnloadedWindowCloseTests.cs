#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

// MainWindow syncs the GUI language and FirstRunStartingPointTests writes config.txt: run with them, not beside them.
[Collection("LocalizationSharedState")]
public class UnloadedWindowCloseTests
{
    [Fact]
    public void ClosingAWindowThatNeverLoaded_DoesNotSaveItsForm()
    {
        Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                // A thread count that config.txt does not hold yet: if Close saved the form, the file would hold it.
                var before = File.Exists("config.txt") ? new JsonConfigService().Load("config.txt").Get("最大线程") : null;
                var marker = before == "987" ? "986" : "987";
                var window = new MainWindow();
                window.TextBox_Max.Text = marker;

                window.Close();

                if (File.Exists("config.txt"))
                    Assert.NotEqual(marker, new JsonConfigService().Load("config.txt").Get("最大线程"));
            }
            catch (Exception e) { ex = e; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (ex != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
    }
}
