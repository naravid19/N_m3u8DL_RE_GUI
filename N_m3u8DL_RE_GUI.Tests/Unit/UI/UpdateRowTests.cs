#nullable enable
using System;
using System.Windows;
using System.Windows.Automation;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>The one button of the app's update row, and the notice that leads to it.</summary>
[Collection("LocalizationSharedState")]
public class UpdateRowTests
{
    [Fact]
    public void EachStepSaysWhereItIsAndOffersTheNextOne() => WithWindow(window =>
    {
        (string, string, string?) Row() => (window.TextBlock_UpdateStatus.Text,
            (string)window.Button_CheckUpdate.Content, AutomationProperties.GetName(window.Button_CheckUpdate));

        Assert.Equal(("", "Check now", "Check for GUI updates now"), Row());
        Assert.Equal(Visibility.Collapsed, window.Button_UpdateBadge.Visibility);

        // A test runs from a folder of DLLs, which is not replaced in place.
        window.ShowUpdate(UpdateStep.Available, "v9.9.9");
        Assert.Equal(("v9.9.9 available!", "Open download page", "Open download page"), Row());
        Assert.Equal(Visibility.Visible, window.Button_UpdateBadge.Visibility);
        Assert.Equal(Visibility.Visible, window.TextBlock_UpdateNotes.Visibility);

        window.ShowUpdate(UpdateStep.Downloading, "v9.9.9");
        Assert.Equal(("Downloading v9.9.9: 0%", "Cancel", "Cancel"), Row());

        window.ShowUpdate(UpdateStep.Ready, "v9.9.9");
        Assert.Equal(("v9.9.9 is ready. It installs when the app closes.", "Restart now", "Restart now"), Row());

        LanguageService.Default.SetLanguage("zh-CN");
        UiRender.UseResources(window, "Dark", "zh-CN");
        Assert.Equal(("v9.9.9 已就绪，关闭应用时安装。", "立即重启", "立即重启"), Row());
    });

    [Theory]
    [InlineData(UpdateFailure.Download, "The download did not finish. Check your connection and try again.")]
    [InlineData(UpdateFailure.Damaged, "The download does not match the release, so it was not installed. Try again later.")]
    [InlineData(UpdateFailure.Folder, "The app folder cannot be written, or the disk is full. Get the new version from its download page.")]
    public void AFailureSaysWhatToDoAndKeepsTheOffer(UpdateFailure reason, string text) => WithWindow(window =>
    {
        window.ShowUpdate(UpdateStep.Downloading, "v9.9.9");
        window.ShowUpdateFailure(reason);

        Assert.Equal(text, window.TextBlock_UpdateStatus.Text);
        Assert.Equal(Visibility.Visible, window.Button_UpdateBadge.Visibility);
        Assert.Equal(Visibility.Visible, window.TextBlock_UpdateNotes.Visibility);
    });

    [Fact]
    public void OneWindowDownloadsAnUpdateAtATime() => WithWindow(window =>
    {
        window.ShowUpdate(UpdateStep.Available, "v9.9.9");

        using (App.ClaimUpdate())   // the other window
            window.DownloadGuiUpdateAsync().GetAwaiter().GetResult();

        Assert.Equal("The other app window already has this update. Close this window, then install it there.", window.TextBlock_UpdateStatus.Text);
        Assert.Equal("Open download page", window.Button_CheckUpdate.Content);
        using var free = App.ClaimUpdate();
        Assert.NotNull(free);
    });

    [Fact]
    public void TheNoticeOpensTheRow() => WithWindow(window =>
    {
        window.ShowUpdate(UpdateStep.Available, "v9.9.9");
        window.NavigateTo(ShellPage.Downloads);

        window.Button_UpdateBadge.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        Assert.Equal(ShellPage.Settings, window.CurrentPage);
    });

    private static void WithWindow(Action<MainWindow> test) => UiRender.RunInStaKeepingLanguage(() =>
    {
        LanguageService.Default.SetLanguage("en-US");
        var window = new MainWindow();
        try
        {
            UiRender.UseResources(window, "Dark", "en-US");
            window.ShowLoadedState();
            test(window);
        }
        finally
        {
            window.Close();
        }
    });
}
