#nullable enable
using System.Windows.Automation;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using N_m3u8DL_RE_GUI.Views;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Tool Check can take up to 40 s. A button that only greys out for that long looks broken, so
/// the busy button says "Checking..." and its accessible name says the same.
/// </summary>
[Collection("LocalizationSharedState")]
public class ToolCheckRunningTests
{
    [Fact]
    public void CheckToolsButtons_SayCheckingWhileItRuns_ThenTheirOwnWords()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                UiRender.UseResources(window, "Dark", "en-US");
                window.ShowToolCheckRunning(true);
                Assert.Equal("Checking...", window.Button_CheckTools.Content);
                Assert.Equal("Checking...", window.Button_EngineDoctor.Content);
                Assert.Equal("Checking...", AutomationProperties.GetName(window.Button_EngineDoctor));

                window.ShowToolCheckRunning(false);
                Assert.Equal(LanguageService.Default.GetString("Str_CheckToolsLink", "?"), window.Button_CheckTools.Content);
                Assert.Equal(LanguageService.Default.GetString("Str_CheckDoctorNow", "?"), window.Button_EngineDoctor.Content);
                Assert.Equal(LanguageService.Default.GetString("Str_CheckDoctorNow", "?"), AutomationProperties.GetName(window.Button_EngineDoctor));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void TryAgain_SaysCheckingAndLocksTheDialogWhileItRuns()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var dialog = new EngineDoctorWindow(new EngineDoctorResult(EngineDoctorStatus.Timeout));
            try
            {
                UiRender.UseResources(dialog, "Dark", "en-US");
                dialog.ShowChecking(true);
                Assert.Equal("Checking...", dialog.Button_TryAgain.Content);
                Assert.False(dialog.Button_TryAgain.IsEnabled);
                Assert.False(dialog.Button_Close.IsEnabled);

                dialog.ShowChecking(false);
                Assert.Equal(LanguageService.Default.GetString("Str_DoctorTryAgain", "?"), dialog.Button_TryAgain.Content);
                Assert.True(dialog.Button_Close.IsEnabled);
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    [Fact]
    public void OpenToolCheck_PutsTheButtonsBack_BeforeShowingTheResult()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task OpenToolCheckAsync(");
        var restore = body.IndexOf("ShowToolCheckRunning(false)");
        Assert.True(body.IndexOf("ShowToolCheckRunning(true)") >= 0, "the buttons never say Checking");
        Assert.True(restore >= 0 && restore < body.IndexOf("ShowDialog()"), "the buttons still say Checking while the result is open");
    }
}
