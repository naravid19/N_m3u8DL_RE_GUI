#nullable enable
using System;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class DiscardConfirmationViewModelTests
{
    [Theory]
    [InlineData("en-US", "Discard the unfinished download?", "Delete 384 MB", "No files on disk")]
    [InlineData("zh-CN", "放弃未完成的下载？", "删除 384 MB", "磁盘上没有文件")]
    [InlineData("zh-TW", "放棄未完成的下載？", "刪除 384 MB", "磁碟上沒有檔案")]
    public void Properties_AreLocalizedAcrossCultures(string culture, string expectedTitle, string expectedDeleteBtn, string expectedNoFolder)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var vm = new DiscardConfirmationViewModel("seminar-week3", "384 MB", null);

            Assert.Equal(expectedTitle, vm.TitleText);
            Assert.Equal(expectedDeleteBtn, vm.DeleteButtonText);
            Assert.Equal(expectedDeleteBtn, vm.DeleteButtonAccessibleName);
            Assert.Equal(expectedNoFolder, vm.FolderPathDisplay);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void Construction_FromResumeJob_PopulatesProperties()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: "video-ep1",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: DateTimeOffset.UtcNow,
                ExistingBytes: 384L * 1024 * 1024,
                JobId: "job1"
            );

            var vm = new DiscardConfirmationViewModel(job, @"D:\Videos\.nre-tmp\job1");

            Assert.Equal("video-ep1", vm.DownloadName);
            Assert.Equal("384 MB", vm.SizeOnDisk);
            Assert.Equal(@"D:\Videos\.nre-tmp\job1", vm.FolderPath);
            Assert.Equal(@"D:\Videos\.nre-tmp\job1", vm.FolderPathDisplay);
            Assert.Equal("Delete 384 MB", vm.DeleteButtonText);
            Assert.Equal("Download: video-ep1", vm.DownloadRowAccessibleName);
            Assert.Equal("On disk: 384 MB", vm.SizeRowAccessibleName);
            Assert.Equal(@"Folder: D:\Videos\.nre-tmp\job1", vm.FolderRowAccessibleName);
            Assert.Equal(@"video-ep1, 384 MB, D:\Videos\.nre-tmp\job1", vm.ToString());
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void Construction_FromResumeJob_WithEmptyName_FallsBackToUnnamedString()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: "",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: DateTimeOffset.UtcNow,
                ExistingBytes: 1024,
                JobId: "job1"
            );

            var vm = new DiscardConfirmationViewModel(job, null);

            Assert.Equal("Unfinished download", vm.DownloadName);
            Assert.Equal("1.0 KB", vm.SizeOnDisk);
            Assert.Equal("No files on disk", vm.FolderPathDisplay);
            Assert.Equal("Folder: No files on disk", vm.FolderRowAccessibleName);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void LanguageChange_RaisesPropertyChanged()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var vm = new DiscardConfirmationViewModel("test", "10 MB", null);

            var changedProps = new System.Collections.Generic.HashSet<string>();
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != null) changedProps.Add(e.PropertyName);
            };

            LanguageService.Default.SetLanguage("zh-CN");

            Assert.Contains(nameof(DiscardConfirmationViewModel.TitleText), changedProps);
            Assert.Contains(nameof(DiscardConfirmationViewModel.DeleteButtonText), changedProps);
            Assert.Contains(nameof(DiscardConfirmationViewModel.FolderPathDisplay), changedProps);
            Assert.Contains(nameof(DiscardConfirmationViewModel.DownloadRowAccessibleName), changedProps);
            Assert.Contains(nameof(DiscardConfirmationViewModel.SizeRowAccessibleName), changedProps);
            Assert.Contains(nameof(DiscardConfirmationViewModel.FolderRowAccessibleName), changedProps);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }
}
