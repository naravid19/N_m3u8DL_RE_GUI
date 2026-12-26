#nullable enable
using System;
using System.Windows;
using System.Windows.Controls;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// The shell adapts to the screen: an icon rail on a narrow window, and pages that stop growing
/// on a wide one. Laid out offscreen like the gallery.
/// </summary>
[Collection("LocalizationSharedState")]
public class ShellLayoutTests
{
    private static void AtWidth(double clientWidth, Action<MainWindow> check, double clientHeight = 800)
    {
        UiRender.RunInSta(() =>
        {
            var window = new MainWindow();
            try
            {
                UiRender.UseResources(window, "Dark", "en-US");
                UiRender.Layout(window, clientWidth, clientHeight);
                check(window);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void WindowMinimum_FitsSnappedHalvesAndA720pScreenAt150Percent()
    {
        // Half of a 1280 px wide desktop (1920x1080 at 150%), and the ~448 px of height a
        // 1280x720 screen at 150% leaves above the taskbar.
        UiRender.RunInSta(() =>
        {
            var window = new MainWindow();
            Assert.True(window.MinWidth <= 640, $"MinWidth {window.MinWidth}");
            Assert.True(window.MinHeight <= 440, $"MinHeight {window.MinHeight}");
            window.Close();
        });
    }

    [Fact]
    public void Sidebar_IsAnIconRailWithTooltips_BelowTheCompactWidth()
    {
        AtWidth(MainWindow.CompactSidebarBelow - 1, w =>
        {
            Assert.Equal(64, w.Column_Sidebar.ActualWidth);
            Assert.True(ToolTipService.GetIsEnabled(w.Nav_Downloads));
            Assert.Equal(Visibility.Collapsed, w.Grid_Shell.Resources["ShellLabelVisibility"]);
        });
    }

    [Fact]
    public void Sidebar_ShowsLabels_FromTheCompactWidthUp()
    {
        AtWidth(MainWindow.CompactSidebarBelow, w =>
        {
            Assert.Equal(232, w.Column_Sidebar.ActualWidth);
            Assert.False(ToolTipService.GetIsEnabled(w.Nav_Downloads));
            Assert.Equal(Visibility.Visible, w.Grid_Shell.Resources["ShellLabelVisibility"]);
        });
    }

    [Fact]
    public void Pages_StopGrowingAndCenter_OnA4KScreen()
    {
        AtWidth(3840, w =>
        {
            var max = (double)w.Grid_Shell.Resources["PageMaxWidth"];
            foreach (var page in new FrameworkElement[] { w.Page_Downloads, w.Page_NewDownload, w.Page_Settings })
            {
                page.Visibility = Visibility.Visible;
                page.UpdateLayout();
                Assert.Equal(max, page.ActualWidth);
                var host = (FrameworkElement)page.Parent;
                var left = page.TranslatePoint(new Point(0, 0), host).X;
                Assert.InRange(left - (host.ActualWidth - page.ActualWidth) / 2, -1, 1);
            }
        });
    }

    [Fact]
    public void LogPanel_IsShorter_OnAShortWindow_SoFourJobRowsStillShow()
    {
        AtWidth(1280, w => Assert.Equal(150, w.Grid_OutputContent.Height));
        AtWidth(640, w => Assert.InRange(w.Grid_OutputContent.Height, 72, 110), clientHeight: 409);
    }

    [Fact]
    public void SettingsCards_KeepAGap_WhenTheyStandInOneColumn()
    {
        AtWidth(640, w =>
        {
            w.NavigateTo(ShellPage.Settings);
            w.UpdateLayout();
            var bottom = w.Panel_SettingsLeft.TranslatePoint(new Point(0, w.Panel_SettingsLeft.ActualHeight), w.Grid_SettingsColumns).Y;
            Assert.InRange(w.Panel_SettingsRight.TranslatePoint(new Point(0, 0), w.Grid_SettingsColumns).Y - bottom, 13, 17);
        });
    }
}
