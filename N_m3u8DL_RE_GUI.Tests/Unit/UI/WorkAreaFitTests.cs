#nullable enable
using System.Windows;
using N_m3u8DL_RE_GUI.Views;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

public class WorkAreaFitTests
{
    // A 1280x720 screen at 150% scaling, less the taskbar.
    private static readonly Rect SmallScreen = new(0, 0, 853, 448);

    [Fact]
    public void ShrinksAWindowAndItsMinimum_ToAShortScreen()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Width = 820, Height = 710, MinWidth = 700, MinHeight = 460 };
            WorkAreaFit.Apply(window, SmallScreen);
            Assert.Equal(448, window.Height);
            Assert.Equal(448, window.MinHeight);
            Assert.Equal(820, window.Width);
            window.Close();
        });
    }

    [Fact]
    public void LeavesAWindowThatFits_AsItIs()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Width = 520, Height = 300, MinHeight = 240, MaxHeight = 400 };
            WorkAreaFit.Apply(window, SmallScreen);
            Assert.Equal((520.0, 300.0, 240.0, 400.0), (window.Width, window.Height, window.MinHeight, window.MaxHeight));
            window.Close();
        });
    }

    [Fact]
    public void MovesAWindowUp_WhenItsBottomIsBelowTheWorkArea()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Width = 400, Height = 300, Top = 300 };
            WorkAreaFit.Apply(window, SmallScreen);
            Assert.Equal(148, window.Top);
            window.Close();
        });
    }

    [Fact]
    public void CapsTheMaximumHeight_OfAWindowSizedToItsContent()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Width = 520, SizeToContent = SizeToContent.Height, MaxHeight = 520 };
            WorkAreaFit.Apply(window, SmallScreen);
            Assert.Equal(448, window.MaxHeight);
            window.Close();
        });
    }

    // A smaller second monitor to the right of a 1920-wide primary one.
    private static readonly Rect SecondScreen = new(1920, 0, 1280, 680);

    [Fact]
    public void MovesAWindowBackOntoItsMonitor_WhenItHangsOverAnEdge()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Width = 820, Height = 500, Left = 2800, Top = -40 };
            WorkAreaFit.Apply(window, SecondScreen);
            Assert.Equal((2380.0, 0.0), (window.Left, window.Top));
            window.Close();
        });
    }

    [Fact]
    public void ReadsTheWorkAreaOfTheMonitorTheWindowIsOn()
    {
        UiRender.RunInSta(() =>
        {
            var window = new Window { Left = 100, Top = 100, Width = 400, Height = 300 };
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            // The test machine has the window on its primary monitor, whose work area WPF also reports.
            var work = WorkAreaFit.WorkAreaOf(window);
            var primary = SystemParameters.WorkArea;
            Assert.Equal(primary.Width, work.Width, 0);
            Assert.Equal(primary.Height, work.Height, 0);
            Assert.Equal(primary.Top, work.Top, 0);
            window.Close();
        });
    }
}
