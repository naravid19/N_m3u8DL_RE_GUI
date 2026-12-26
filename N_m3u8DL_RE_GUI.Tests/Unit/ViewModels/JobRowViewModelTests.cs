#nullable enable
using System.Threading.Tasks;
using System.Windows;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class JobRowViewModelTests
{
    private static DownloadJob CreateJob(JobKind kind, string? url = null)
    {
        var job = new DownloadJob("job-1", kind, "Test Job", (_, _) => Task.FromResult(JobOutcome.Succeeded));
        if (!string.IsNullOrEmpty(url))
        {
            job.Options = new DownloadOptions { Input = url };
        }
        return job;
    }

    [Theory]
    [InlineData(JobKind.Engine, "Engine")]
    [InlineData(JobKind.Cloudflare, "CF")]
    [InlineData(JobKind.Abyss, "Abyss")]
    [InlineData(JobKind.Batch, "Batch")]
    public void KindBadgeText_ReturnsExpectedLabel_InDefaultEnglish(JobKind kind, string expected)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var row = new JobRowViewModel(CreateJob(kind));
            Assert.Equal(expected, row.KindBadgeText);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Theory]
    [InlineData("zh-CN", JobKind.Engine, "引擎")]
    [InlineData("zh-CN", JobKind.Cloudflare, "CF")]
    [InlineData("zh-CN", JobKind.Abyss, "Abyss")]
    [InlineData("zh-CN", JobKind.Batch, "批量")]
    [InlineData("zh-TW", JobKind.Engine, "引擎")]
    [InlineData("zh-TW", JobKind.Cloudflare, "CF")]
    [InlineData("zh-TW", JobKind.Abyss, "Abyss")]
    [InlineData("zh-TW", JobKind.Batch, "批次")]
    public void KindBadgeText_ReturnsLocalizedLabels(string culture, JobKind kind, string expected)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var row = new JobRowViewModel(CreateJob(kind));
            Assert.Equal(expected, row.KindBadgeText);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void KindBadgeText_UpdatesProperty_WhenLanguageChanges()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var row = new JobRowViewModel(CreateJob(JobKind.Engine));
            Assert.Equal("Engine", row.KindBadgeText);

            string? changedProp = null;
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(JobRowViewModel.KindBadgeText))
                {
                    changedProp = e.PropertyName;
                }
            };

            LanguageService.Default.SetLanguage("zh-CN");
            Assert.Equal("引擎", row.KindBadgeText);
            Assert.Equal(nameof(JobRowViewModel.KindBadgeText), changedProp);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void Subline_And_SublineVisibility_WhenUrlIsKnown()
    {
        var job = CreateJob(JobKind.Engine, "https://cdn.example.com/video.m3u8");
        var row = new JobRowViewModel(job);

        Assert.Equal("cdn.example.com · HLS", row.Subline);
        Assert.Equal(Visibility.Visible, row.SublineVisibility);
    }

    [Fact]
    public void Subline_And_SublineVisibility_WhenUrlIsMissing()
    {
        var job = CreateJob(JobKind.Engine, null);
        var row = new JobRowViewModel(job);

        Assert.Equal(string.Empty, row.Subline);
        Assert.Equal(Visibility.Collapsed, row.SublineVisibility);
    }

    [Fact]
    public void Subline_And_SublineVisibility_ForAbyssJobWithoutUrl()
    {
        var job = CreateJob(JobKind.Abyss, null);
        var row = new JobRowViewModel(job);

        Assert.Equal("Abyss player", row.Subline);
        Assert.Equal(Visibility.Visible, row.SublineVisibility);
    }

    [Fact]
    public void Subline_Updates_WhenJobReportsProgress()
    {
        var job = CreateJob(JobKind.Engine, "https://cdn.example.com/video.mpd");
        var row = new JobRowViewModel(job);

        bool sublineChanged = false;
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JobRowViewModel.Subline))
                sublineChanged = true;
        };

        job.ReportProgress(10);
        Assert.True(sublineChanged);
    }

    [Theory]
    [InlineData("en-US", JobState.Running, "Running")]
    [InlineData("en-US", JobState.Queued, "Queued")]
    [InlineData("en-US", JobState.Stopping, "Stopping")]
    [InlineData("en-US", JobState.Succeeded, "Completed")]
    [InlineData("en-US", JobState.Failed, "Failed")]
    [InlineData("en-US", JobState.Cancelled, "Stopped")]
    [InlineData("zh-CN", JobState.Running, "运行中")]
    [InlineData("zh-CN", JobState.Queued, "排队中")]
    [InlineData("zh-CN", JobState.Stopping, "正在停止")]
    [InlineData("zh-CN", JobState.Succeeded, "已完成")]
    [InlineData("zh-CN", JobState.Failed, "失败")]
    [InlineData("zh-CN", JobState.Cancelled, "已停止")]
    [InlineData("zh-TW", JobState.Running, "執行中")]
    [InlineData("zh-TW", JobState.Queued, "佇列中")]
    [InlineData("zh-TW", JobState.Stopping, "正在停止")]
    [InlineData("zh-TW", JobState.Succeeded, "已完成")]
    [InlineData("zh-TW", JobState.Failed, "失敗")]
    [InlineData("zh-TW", JobState.Cancelled, "已停止")]
    public void StateAccessibleName_ReturnsExpectedLabelAcrossCultures(string culture, JobState state, string expected)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var job = CreateJob(JobKind.Engine);
            job.SetState(state);
            var row = new JobRowViewModel(job);
            Assert.Equal(expected, row.StateAccessibleName);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void ProgressPercentText_NamesTheStateUntilThereIsProgress()
    {
        WithEnglish(() =>
        {
            var job = CreateJob(JobKind.Engine);
            var row = new JobRowViewModel(job);

            Assert.Equal("Queued", row.ProgressPercentText);

            job.SetState(JobState.Running);
            Assert.Equal("Connecting", row.ProgressPercentText);

            job.ReportProgress(45);
            Assert.Equal("45%", row.ProgressPercentText);

            job.SetState(JobState.Stopping);
            Assert.Equal("Stopping", row.ProgressPercentText);

            job.SetState(JobState.Succeeded);
            job.ReportProgress(100);
            Assert.Equal("100%", row.ProgressPercentText);
        });
    }

    [Fact]
    public void RowDetail_ShowsTheCauseOfAFailure_InTheErrorTone()
    {
        WithEnglish(() =>
        {
            var job = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var row = new JobRowViewModel(job);
            job.SetState(JobState.Running);
            job.AppendLog("12:41:43.000 WARN : HTTP 403 at segment 118 of 530");
            job.SetStatus("Download failed — open the Log for details.");
            job.SetState(JobState.Failed);

            Assert.Equal("HTTP 403 at segment 118 of 530", row.RowDetail);
            Assert.Equal(JobRowTone.Error, row.RowDetailTone);
        });
    }

    [Fact]
    public void RowDetail_FallsBackToTheStatus_WhenAFailureNamedNoCause()
    {
        WithEnglish(() =>
        {
            var job = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var row = new JobRowViewModel(job);
            job.SetStatus("Download failed — open the Log for details.");
            job.SetState(JobState.Failed);

            Assert.Equal("Download failed — open the Log for details.", row.RowDetail);
            Assert.Equal(JobRowTone.Error, row.RowDetailTone);
        });
    }

    [Fact]
    public void RowDetail_ShowsWhyAJobIsStillConnecting_ButNotWarningsMidDownload()
    {
        WithEnglish(() =>
        {
            var job = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var row = new JobRowViewModel(job);
            job.SetState(JobState.Running);
            job.AppendLog("07:07:42.314 WARN : Connection refused (4/10)");

            Assert.Equal("Connection refused (4/10)", row.RowDetail);
            Assert.Equal(JobRowTone.Warning, row.RowDetailTone);

            job.ReportProgress(30);
            Assert.Equal("cdn.example.com · HLS", row.RowDetail);
            Assert.Equal(JobRowTone.Normal, row.RowDetailTone);
        });
    }

    // A long video stays under 1% for a while. With bytes on the row it is not connecting any more.
    [Fact]
    public void ARowWithBytes_IsDownloading_EvenAtZeroPercent()
    {
        WithEnglish(() =>
        {
            var job = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var row = new JobRowViewModel(job);
            job.SetState(JobState.Running);
            job.AppendLog("07:07:42.314 WARN : Reading media info...");
            job.ReportProgress(new DownloadProgress(0, "1.16MB", "846.18MB", "4.51MBps", null));

            Assert.Equal("0%", row.ProgressPercentText);
            Assert.False(row.IsIndeterminate);
            Assert.Equal("cdn.example.com · HLS", row.RowDetail);
            Assert.Equal(JobRowTone.Normal, row.RowDetailTone);
        });
    }

    [Fact]
    public void RowDetail_SaysWhoStoppedIt_AndWhereItWasSaved()
    {
        WithEnglish(() =>
        {
            var stopped = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var stoppedRow = new JobRowViewModel(stopped);
            stopped.SetStatus("Cancelled.");
            stopped.SetState(JobState.Cancelled);
            Assert.Equal("Stopped by you", stoppedRow.RowDetail);

            var saved = CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8");
            var savedRow = new JobRowViewModel(saved);
            saved.SetStatus(@"Saved to D:\Videos");
            saved.SetState(JobState.Succeeded);
            Assert.Equal(@"Saved to D:\Videos", savedRow.RowDetail);
            Assert.Equal(JobRowTone.Normal, savedRow.RowDetailTone);
        });
    }

    [Fact]
    public void RowDetail_IsTheSourceLine_WhileQueued()
    {
        var row = new JobRowViewModel(CreateJob(JobKind.Engine, "https://cdn.example.com/a.m3u8"));
        Assert.Equal("cdn.example.com · HLS", row.RowDetail);
        Assert.Equal(Visibility.Visible, row.RowDetailVisibility);
    }

    private static void WithEnglish(System.Action body)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            body();
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void ToString_NamesTheJobAndItsState_ForScreenReaders()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = CreateJob(JobKind.Engine);
            job.SetState(JobState.Failed);

            Assert.Equal("Test Job, Failed", new JobRowViewModel(job).ToString());
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void SizeText_WhenDualSizePresent_FormatsBothJoinedBySlash()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        job.ReportProgress(new DownloadProgress(60, "505.17MB", "846.18MB", "4.51MBps", "00:00:58"));
        var row = new JobRowViewModel(job);

        Assert.Equal("505.17MB / 846.18MB", row.SizeText);
    }

    [Fact]
    public void SizeText_WhenJobSucceeded_KeepsFinalSize()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        job.ReportProgress(new DownloadProgress(60, "505.17MB", "846.18MB", "4.51MBps", "00:00:58"));
        var row = new JobRowViewModel(job);

        job.SetState(JobState.Succeeded);
        Assert.Equal("846.18MB", row.SizeText);
        Assert.Equal("—", row.SpeedText);
        Assert.Equal("—", row.TimeLeftText);
    }

    [Fact]
    public void SizeText_ForLiveJobWithOnlyRecordedSize_ShowsRecordedSize()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        job.ReportProgress(new DownloadProgress(35, "1,904 MB", null, "0.8 MB/s", null));
        var row = new JobRowViewModel(job);

        Assert.Equal("1,904 MB", row.SizeText);
        Assert.Equal("0.8 MB/s", row.SpeedText);
        Assert.Equal("—", row.TimeLeftText);
    }

    [Fact]
    public void SizeSpeedTimeLeft_WhenQueued_ShowEmDashes()
    {
        var job = CreateJob(JobKind.Engine);
        var row = new JobRowViewModel(job);

        Assert.Equal("—", row.SizeText);
        Assert.Equal("—", row.SpeedText);
        Assert.Equal("—", row.TimeLeftText);
    }

    [Fact]
    public void SpeedText_WhenRunning_ShowsSpeed_AndWhenStopped_ShowsEmDash()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        job.ReportProgress(new DownloadProgress(50, null, null, "4.51MBps", null));
        var row = new JobRowViewModel(job);

        Assert.Equal("4.51MBps", row.SpeedText);

        job.SetState(JobState.Cancelled);
        Assert.Equal("—", row.SpeedText);
    }

    [Fact]
    public void TimeLeftText_WhenRunning_ShowsTimeLeft_AndWhenUnknown_ShowsEmDash()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        job.ReportProgress(new DownloadProgress(50, null, null, "1.20MBps", "00:00:58"));
        var row = new JobRowViewModel(job);

        Assert.Equal("00:00:58", row.TimeLeftText);

        job.ReportProgress(new DownloadProgress(50, null, null, "1.20MBps", null));
        Assert.Equal("—", row.TimeLeftText);
    }

    [Theory]
    [InlineData("en-US", "Size: 500 MB", "Speed: 2 MB/s", "Time left: 00:01:00")]
    [InlineData("zh-CN", "大小: 500 MB", "速度: 2 MB/s", "剩余时间: 00:01:00")]
    [InlineData("zh-TW", "大小: 500 MB", "速度: 2 MB/s", "剩餘時間: 00:01:00")]
    public void AccessibleNames_FollowLanguageAcrossCultures(string culture, string expectedSize, string expectedSpeed, string expectedTime)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var job = CreateJob(JobKind.Engine);
            job.SetState(JobState.Running);
            job.ReportProgress(new DownloadProgress(50, "500 MB", null, "2 MB/s", "00:01:00"));
            var row = new JobRowViewModel(job);

            Assert.Equal(expectedSize, row.SizeAccessibleName);
            Assert.Equal(expectedSpeed, row.SpeedAccessibleName);
            Assert.Equal(expectedTime, row.TimeLeftAccessibleName);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void PropertyChanged_FiresWhenMetricsReported()
    {
        var job = CreateJob(JobKind.Engine);
        job.SetState(JobState.Running);
        var row = new JobRowViewModel(job);

        var changed = new System.Collections.Generic.HashSet<string>();
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changed.Add(e.PropertyName);
        };

        job.ReportProgress(new DownloadProgress(60, "505.17MB", "846.18MB", "4.51MBps", "00:00:58"));

        Assert.Contains(nameof(JobRowViewModel.SizeText), changed);
        Assert.Contains(nameof(JobRowViewModel.SpeedText), changed);
        Assert.Contains(nameof(JobRowViewModel.TimeLeftText), changed);
        Assert.Contains(nameof(JobRowViewModel.SizeAccessibleName), changed);
        Assert.Contains(nameof(JobRowViewModel.SpeedAccessibleName), changed);
        Assert.Contains(nameof(JobRowViewModel.TimeLeftAccessibleName), changed);
    }
}
