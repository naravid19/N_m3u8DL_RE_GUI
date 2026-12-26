#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Windows;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class DropOverlayTests
{
    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex) when (NoteFailure(ex))
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
        {
            throw new AggregateException(error);
        }
    }

    [Fact]
    public void DroppingEachTypeThroughSharedHandler_SetsUrlOrExtractsHar_NavigatesToNewDownload_AndNeverEnqueuesJob()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            var tempDir = Directory.CreateTempSubdirectory("drop-handler-test");
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var m3u8 = Path.Combine(tempDir.FullName, "video.m3u8");
                var mpd = Path.Combine(tempDir.FullName, "manifest.mpd");
                var ism = Path.Combine(tempDir.FullName, "smooth.ism");
                var txt = Path.Combine(tempDir.FullName, "links.txt");
                var png = Path.Combine(tempDir.FullName, "photo.png");

                File.WriteAllText(m3u8, "");
                File.WriteAllText(mpd, "");
                File.WriteAllText(ism, "");
                File.WriteAllText(txt, "http://example.com/stream.m3u8");
                File.WriteAllText(png, "");

                var harFixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Har", "progressive-mp4-ranges.har");
                Assert.True(File.Exists(harFixture), $"Fixture missing at {harFixture}");

                var initialGoEnabled = window.Button_GO.IsEnabled;

                // 1. .m3u8 -> OpenAsLink
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = string.Empty;
                var resM3u8 = window.HandleDroppedPath(m3u8);
                Assert.True(resM3u8);
                Assert.Equal(m3u8, window.TextBox_URL.Text);
                Assert.Equal("video", window.TextBox_Title.Text);
                Assert.Equal(ShellPage.NewDownload, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);

                // 2. .mpd -> OpenAsLink
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = string.Empty;
                var resMpd = window.HandleDroppedPath(mpd);
                Assert.True(resMpd);
                Assert.Equal(mpd, window.TextBox_URL.Text);
                Assert.Equal("manifest", window.TextBox_Title.Text);
                Assert.Equal(ShellPage.NewDownload, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);

                // 3. .ism -> OpenAsLink
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = string.Empty;
                var resIsm = window.HandleDroppedPath(ism);
                Assert.True(resIsm);
                Assert.Equal(ism, window.TextBox_URL.Text);
                Assert.Equal("smooth", window.TextBox_Title.Text);
                Assert.Equal(ShellPage.NewDownload, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);

                // 4. .txt -> BatchList
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = string.Empty;
                window.TextBox_Title.Text = string.Empty;
                var resTxt = window.HandleDroppedPath(txt);
                Assert.True(resTxt);
                Assert.Equal(txt, window.TextBox_URL.Text);
                Assert.Equal(string.Empty, window.TextBox_Title.Text);
                Assert.Equal(ShellPage.NewDownload, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);

                // 5. .har -> HarList
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = string.Empty;
                var resHar = window.HandleDroppedPath(harFixture);
                Assert.True(resHar);
                Assert.False(string.IsNullOrWhiteSpace(window.TextBox_URL.Text));
                Assert.Equal(ShellPage.NewDownload, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);

                // 6. Ignored (.png) -> changes nothing
                window.NavigateTo(ShellPage.Downloads);
                window.TextBox_URL.Text = "unchanged-url";
                var resIgnored = window.HandleDroppedPath(png);
                Assert.False(resIgnored);
                Assert.Equal("unchanged-url", window.TextBox_URL.Text);
                Assert.Equal(ShellPage.Downloads, window.CurrentPage);
                Assert.Empty(window.ListView_Jobs.Items);
                Assert.Equal(initialGoEnabled, window.Button_GO.IsEnabled);
            }
            finally
            {
                CloseForGood(window);
                tempDir.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void OverlayState_ShownForFileDrag_HiddenAfterLeaveOrDrop_ShowsIgnoredLine_AndNotHitTestVisible()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            var tempDir = Directory.CreateTempSubdirectory("drop-overlay-state-test");
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var m3u8 = Path.Combine(tempDir.FullName, "stream.m3u8");
                var png = Path.Combine(tempDir.FullName, "image.png");
                File.WriteAllText(m3u8, "");
                File.WriteAllText(png, "");

                // (c) IsHitTestVisible is false, Focusable is false, initial Visibility is Collapsed
                Assert.False(window.Grid_DropOverlay.IsHitTestVisible);
                Assert.False(window.Grid_DropOverlay.Focusable);
                Assert.Equal(Visibility.Collapsed, window.Grid_DropOverlay.Visibility);

                // Drag over with valid file -> overlay shown with destination
                window.ShowDropOverlay(new[] { m3u8 });
                Assert.Equal(Visibility.Visible, window.Grid_DropOverlay.Visibility);
                Assert.Contains("Destination:", window.TextBlock_DropHoverStatus.Text);
                Assert.Contains("stream.m3u8", window.TextBlock_DropHoverStatus.Text);

                // Drag leave / drop -> overlay hidden
                window.HideDropOverlay();
                Assert.Equal(Visibility.Collapsed, window.Grid_DropOverlay.Visibility);

                // Drag over with unknown/ignored file -> overlay shows "This file type is ignored"
                window.ShowDropOverlay(new[] { png });
                Assert.Equal(Visibility.Visible, window.Grid_DropOverlay.Visibility);
                Assert.Equal(LanguageService.Default.GetString("Str_DropOverlayIgnored"), window.TextBlock_DropHoverStatus.Text);

                // Hide overlay
                window.HideDropOverlay();
                Assert.Equal(Visibility.Collapsed, window.Grid_DropOverlay.Visibility);

                // Multi-file drag over -> shows first file is used and total file count
                window.ShowDropOverlay(new[] { m3u8, png });
                Assert.Equal(Visibility.Visible, window.Grid_DropOverlay.Visibility);
                Assert.Contains("first file (stream.m3u8)", window.TextBlock_DropHoverStatus.Text);
                Assert.Contains("2 files dropped", window.TextBlock_DropHoverStatus.Text);
            }
            finally
            {
                CloseForGood(window);
                tempDir.Delete(recursive: true);
            }
        });
    }

    // The window handlers run first (Preview events tunnel from the window down). They must leave a drop
    // on the Mux and Key boxes to those boxes, and take every other drop, the link box included.
    [Fact]
    public void WindowDropHandler_LeavesMuxAndKeyBoxesAlone_AndTakesEverythingElse()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                Assert.True(window.IsSpecificDropTarget(window.TextBox_MuxJson));
                Assert.True(window.IsSpecificDropTarget(window.TextBox_Key));
                Assert.False(window.IsSpecificDropTarget(window.TextBox_URL));
                Assert.False(window.IsSpecificDropTarget(window.TextBox_Title));
                Assert.False(window.IsSpecificDropTarget(window.Page_Downloads));
                Assert.False(window.IsSpecificDropTarget(null));
            }
            finally
            {
                CloseForGood(window);
            }
        });
    }

    // Window drops run through Dispatcher.BeginInvoke, so the link box must not also keep its own drop handler:
    // two handlers for one drop would open the HAR picker twice.
    [Fact]
    public void LinkBox_HasNoDropHandlerOfItsOwn()
    {
        var xaml = System.IO.File.ReadAllText(System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(typeof(DropOverlayTests).Assembly.Location)!, "..", "..", "..", "..",
            "N_m3u8DL_RE_GUI", "MainWindow.xaml"));
        Assert.DoesNotContain("TextBox_URL_PreviewDrop", xaml);
        Assert.Contains("Window_PreviewDrop", xaml);
    }
}
