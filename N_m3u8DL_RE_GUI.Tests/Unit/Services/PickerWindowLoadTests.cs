#nullable enable
using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Threading;
using N_m3u8DL_RE_GUI.Core.Abyss;
using N_m3u8DL_RE_GUI.Core.Capture;
using N_m3u8DL_RE_GUI.Views;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

/// <summary>
/// A window's XAML is only parsed when it is constructed, so a typo in a resource path or a
/// style key surfaces as a crash the first time a user opens the dialog. This constructs both
/// pickers for real and fails here instead. One test, one STA thread: a WPF window is tied to the
/// thread that created it.
/// </summary>
[Collection("LocalizationSharedState")]
public class PickerWindowLoadTests
{
    [Fact]
    public void BothPickerWindowsLoadWithTheSharedStyles()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // The shared PickerStyles dictionary is a pack:// URI; touching PackUriHelper registers the
                // scheme. Do NOT create a System.Windows.Application here: it is process-wide, and
                // LanguageService.UpdateWpfResourceDictionary marshals onto Application.Current's dispatcher,
                // which dies with this thread. Tests that switch language then hang or crash the test host.
                _ = PackUriHelper.UriSchemePack;

                var abyss = new AbyssQualityWindow(AbyssSourceChoice.Ranked(new[]
                {
                    new AbyssSource { Label = "720p", Size = 200, Codec = "h264" },
                    new AbyssSource { Label = "1080p", Size = 400, Codec = "h264" },
                }));
                Assert.Equal(2, abyss.List_Qualities.Items.Count);
                Assert.Equal(0, abyss.List_Qualities.SelectedIndex);
                Assert.Null(abyss.Selected);

                var stream = new StreamPickerWindow(new List<CapturedRequest>
                {
                    new("https://a.example/master.m3u8", new List<CapturedHeader>(), CapturedStreamKind.Hls),
                });
                Assert.Single(stream.List_Candidates.Items);
                Assert.Equal(0, stream.List_Candidates.SelectedIndex);

                var doctorReport = new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorReport(
                    "N_m3u8DL-RE 0.6.0", "Windows", "X64", "X64", ".NET 9", false,
                    "en-US", "en-US", @"C:\Tools\N_m3u8DL-RE.exe", @"C:\Tools", null, false, false,
                    new[] { new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorTool("ffmpeg", true, false, @"C:\Tools\ffmpeg.exe", "ok", "7.0", 0, null) });
                var doctor = new EngineDoctorWindow(doctorReport);
                Assert.NotNull(doctor);
                Assert.Equal(System.Windows.Visibility.Collapsed, doctor.Border_RequiredBanner.Visibility);

                var missingRequiredReport = new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorReport(
                    "N_m3u8DL-RE 0.6.0", "Windows", "X64", "X64", ".NET 9", false,
                    "en-US", "en-US", @"C:\Tools\N_m3u8DL-RE.exe", @"C:\Tools", null, false, false,
                    new[] { new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorTool("ffmpeg", true, false, null, "missing", null, null, null) });
                var doctorMissing = new EngineDoctorWindow(missingRequiredReport);
                Assert.NotNull(doctorMissing);
                Assert.Equal(System.Windows.Visibility.Visible, doctorMissing.Border_RequiredBanner.Visibility);
                Assert.Equal("Set ffmpeg path", doctorMissing.Button_BannerAction.Content);

                var doctorTimeout = new EngineDoctorWindow(new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorResult(N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorStatus.Timeout));
                Assert.NotNull(doctorTimeout);
                Assert.Equal(System.Windows.Visibility.Collapsed, doctorTimeout.Grid_ToolsTable.Visibility);
                Assert.Equal(System.Windows.Visibility.Visible, doctorTimeout.Button_TryAgain.Visibility);

                var doctorUnsupported = new EngineDoctorWindow(new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorResult(N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorStatus.Unsupported), onGetEngine: () => { });
                Assert.NotNull(doctorUnsupported);
                Assert.Equal(System.Windows.Visibility.Collapsed, doctorUnsupported.Grid_ToolsTable.Visibility);
                Assert.Equal(System.Windows.Visibility.Visible, doctorUnsupported.Button_GetEngine.Visibility);

                var closeVm = new N_m3u8DL_RE_GUI.ViewModels.CloseConfirmationViewModel(new[]
                {
                    new N_m3u8DL_RE_GUI.ViewModels.CloseConfirmationJobItem("test-video", "Running")
                });
                var closeWindow = new CloseConfirmationWindow(closeVm);
                Assert.NotNull(closeWindow);
                Assert.Equal(1, closeWindow.List_ActiveJobs.Items.Count);
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, closeWindow.List_ActiveJobs.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, closeWindow.Button_KeepOpen.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, closeWindow.Button_StopAndClose.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.True(closeWindow.Button_KeepOpen.IsDefault);
                Assert.True(closeWindow.Button_KeepOpen.IsCancel);

                var discardVm = new N_m3u8DL_RE_GUI.ViewModels.DiscardConfirmationViewModel("seminar-week3", "384 MB", @"D:\Videos\Streams\.tmp\seminar-week3");
                var discardWindow = new DiscardConfirmationWindow(discardVm);
                Assert.NotNull(discardWindow);
                Assert.Equal("seminar-week3", discardVm.DownloadName);
                Assert.Equal("384 MB", discardVm.SizeOnDisk);
                Assert.Equal(@"D:\Videos\Streams\.tmp\seminar-week3", discardVm.FolderPathDisplay);
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, discardWindow.Button_Keep.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, discardWindow.Button_Delete.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, discardWindow.TextBox_Folder.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.NotEqual(System.Windows.DependencyProperty.UnsetValue, discardWindow.TextBlock_DiscardSizeOnDisk.ReadLocalValue(System.Windows.Automation.AutomationProperties.NameProperty));
                Assert.True(discardWindow.Button_Keep.IsDefault);
                Assert.True(discardWindow.Button_Keep.IsCancel);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "constructing the picker windows did not finish in 60s");
        if (failure is not null)
            throw new Xunit.Sdk.XunitException("Window failed to load: " + failure);
    }
}
