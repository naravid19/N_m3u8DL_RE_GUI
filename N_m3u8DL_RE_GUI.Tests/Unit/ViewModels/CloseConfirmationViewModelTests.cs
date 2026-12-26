#nullable enable
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class CloseConfirmationViewModelTests
{
    private static DownloadJob CreateJob(string id, string name, JobState state)
    {
        var job = new DownloadJob(id, JobKind.Engine, name, (_, _) => Task.FromResult(JobOutcome.Succeeded));
        job.SetState(state);
        return job;
    }

    [Theory]
    [InlineData("en-US", 1, "Stop 1 download and close?")]
    [InlineData("en-US", 4, "Stop 4 downloads and close?")]
    [InlineData("zh-CN", 1, "停止 1 个下载并关闭？")]
    [InlineData("zh-CN", 4, "停止 4 个下载并关闭？")]
    [InlineData("zh-TW", 1, "停止 1 個下載並關閉？")]
    [InlineData("zh-TW", 4, "停止 4 個下載並關閉？")]
    public void TitleText_IsLocalizedAcrossCultures_ForSingleAndMultipleJobs(string culture, int count, string expectedTitle)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var title = CloseConfirmationViewModel.FormatTitle(count);
            Assert.Equal(expectedTitle, title);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void ViewModel_PopulatesItemsAndCount_FromJobs()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");

            var jobs = new[]
            {
                CreateJob("j1", "stream-1", JobState.Running),
                CreateJob("j2", "stream-2", JobState.Queued),
                CreateJob("j3", "stream-3", JobState.Stopping),
            };

            var vm = new CloseConfirmationViewModel(jobs);

            Assert.Equal(3, vm.Count);
            Assert.Equal(3, vm.Jobs.Count);
            Assert.Equal("Stop 3 downloads and close?", vm.TitleText);

            Assert.Equal("stream-1", vm.Jobs[0].Name);
            Assert.Equal("Running", vm.Jobs[0].State);

            Assert.Equal("stream-2", vm.Jobs[1].Name);
            Assert.Equal("Queued", vm.Jobs[1].State);

            Assert.Equal("stream-3", vm.Jobs[2].Name);
            Assert.Equal("Stopping", vm.Jobs[2].State);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void ViewModel_TitleText_UpdatesWhenLanguageChanges()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");

            var vm = new CloseConfirmationViewModel(new[]
            {
                new CloseConfirmationJobItem("job1", "Running")
            });

            Assert.Equal("Stop 1 download and close?", vm.TitleText);

            bool propChanged = false;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CloseConfirmationViewModel.TitleText))
                    propChanged = true;
            };

            LanguageService.Default.SetLanguage("zh-CN");
            Assert.Equal("停止 1 个下载并关闭？", vm.TitleText);
            Assert.True(propChanged);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void JobItem_ToString_NamesTheJobAndItsState_ForScreenReaders()
    {
        Assert.Equal("stream-1, Running", new CloseConfirmationJobItem("stream-1", "Running").ToString());
    }

    [Fact]
    public void CloseConfirmationWindow_XamlStructure_HasAutomationPropertiesNameOnListAndBothButtons()
    {
        var xamlPath = System.IO.Path.Combine(Fixtures.ProjectSource.SolutionRoot(), "N_m3u8DL_RE_GUI", "Views", "CloseConfirmationWindow.xaml");
        var doc = System.Xml.Linq.XDocument.Load(xamlPath);
        var root = doc.Root!;

        var list = root.Descendants().FirstOrDefault(e => e.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "List_ActiveJobs");
        Assert.NotNull(list);
        Assert.NotNull(list.Attribute("AutomationProperties.Name"));

        var keepOpenBtn = root.Descendants().FirstOrDefault(e => e.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "Button_KeepOpen");
        Assert.NotNull(keepOpenBtn);
        Assert.NotNull(keepOpenBtn.Attribute("AutomationProperties.Name"));

        var stopAndCloseBtn = root.Descendants().FirstOrDefault(e => e.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "Button_StopAndClose");
        Assert.NotNull(stopAndCloseBtn);
        Assert.NotNull(stopAndCloseBtn.Attribute("AutomationProperties.Name"));
    }
}
