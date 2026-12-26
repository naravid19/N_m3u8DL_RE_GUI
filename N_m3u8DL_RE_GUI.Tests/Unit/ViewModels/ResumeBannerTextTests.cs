#nullable enable
using System;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class ResumeBannerTextTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FormatTitle_WithNamePresent_IncludesSanitizedNameInQuotes()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: "seminar-week3",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: FixedNow.AddHours(-1),
                ExistingBytes: 1024,
                JobId: "job1"
            );

            var title = ResumeBannerText.FormatTitle(job);
            Assert.Equal("Unfinished download — \"seminar-week3\"", title);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void FormatTitle_WithNameMissing_ReturnsGenericTitle(string? missingName)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: missingName ?? string.Empty,
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: FixedNow.AddHours(-1),
                ExistingBytes: 1024,
                JobId: "job1"
            );

            var title = ResumeBannerText.FormatTitle(job);
            Assert.Equal("Unfinished download", title);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void FormatDetail_WithHostPresent_IncludesFromHost()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: "video",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: FixedNow.AddHours(-2),
                ExistingBytes: 384L * 1024 * 1024,
                JobId: "job1"
            );

            var detail = ResumeBannerText.FormatDetail(job, FixedNow);
            Assert.Equal("384 MB already saved · stopped 2 hours ago · from cdn.example.com", detail);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void FormatDetail_WithHostMissing_OmitsFromHostSection(string? missingHost)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var job = new ResumeJob(
                SaveName: "video",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: missingHost ?? string.Empty,
                StartedAt: FixedNow.AddHours(-2),
                ExistingBytes: 384L * 1024 * 1024,
                JobId: "job1"
            );

            var detail = ResumeBannerText.FormatDetail(job, FixedNow);
            Assert.Equal("384 MB already saved · stopped 2 hours ago", detail);
            Assert.DoesNotContain("from", detail);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(-50L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(384L * 1024 * 1024, "384 MB")]
    [InlineData((long)(2.5 * 1024 * 1024 * 1024), "2.5 GB")]
    public void FormatByteSize_FormatsUnitsCorrectly(long bytes, string expectedSize)
    {
        var formatted = ResumeBannerText.FormatByteSize(bytes);
        Assert.Equal(expectedSize, formatted);
    }

    [Fact]
    public void FormatDetail_WithDefaultOrMissingStartedAt_OmitsStoppedSectionAndNeverPrintsNonsense()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            var jobDefault = new ResumeJob(
                SaveName: "video",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: default,
                ExistingBytes: 100L * 1024 * 1024,
                JobId: "job1"
            );

            var detail = ResumeBannerText.FormatDetail(jobDefault, FixedNow);
            Assert.DoesNotContain("739000", detail);
            Assert.DoesNotContain("days ago", detail);
            Assert.DoesNotContain("stopped", detail);
            Assert.Equal("100 MB already saved · from cdn.example.com", detail);

            var jobMinValue = jobDefault with { StartedAt = DateTimeOffset.MinValue, SourceHost = string.Empty };
            var detailNoHost = ResumeBannerText.FormatDetail(jobMinValue, FixedNow);
            Assert.Equal("100 MB already saved", detailNoHost);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Fact]
    public void FormatDetail_WithFutureStartedAt_NeverPrintsNegativeTime()
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage("en-US");
            // StartedAt is 10 minutes in the future relative to FixedNow
            var jobFuture = new ResumeJob(
                SaveName: "video",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: FixedNow.AddMinutes(10),
                ExistingBytes: 1024,
                JobId: "job1"
            );

            var detail = ResumeBannerText.FormatDetail(jobFuture, FixedNow);
            Assert.DoesNotContain("-", detail);
            Assert.Contains("just now", detail);
            Assert.Equal("1.0 KB already saved · stopped just now · from cdn.example.com", detail);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    [Theory]
    [InlineData("en-US", "Unfinished download — \"video\"", "384 MB already saved · stopped 2 hours ago · from cdn.example.com", "384 MB already saved · from cdn.example.com")]
    [InlineData("zh-CN", "未完成的下载 — “video”", "已保存 384 MB · 停止于 2 小时前 · 来源 cdn.example.com", "已保存 384 MB · 来源 cdn.example.com")]
    [InlineData("zh-TW", "未完成的下載 — 「video」", "已儲存 384 MB · 停止於 2 小時前 · 來源 cdn.example.com", "已儲存 384 MB · 來源 cdn.example.com")]
    public void Build_TranslatesAcrossAllThreeLanguages(string culture, string expectedTitle, string expectedDetailWithTime, string expectedDetailNoTime)
    {
        var prevLang = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var jobWithTime = new ResumeJob(
                SaveName: "video",
                SaveDir: @"D:\Videos",
                TmpDir: @"D:\Videos\.nre-tmp\job1",
                SourceHost: "cdn.example.com",
                StartedAt: FixedNow.AddHours(-2),
                ExistingBytes: 384L * 1024 * 1024,
                JobId: "job1"
            );

            var (title, detailWithTime) = ResumeBannerText.Build(jobWithTime, FixedNow);
            Assert.Equal(expectedTitle, title);
            Assert.Equal(expectedDetailWithTime, detailWithTime);

            var jobNoTime = jobWithTime with { StartedAt = default };
            var (_, detailNoTime) = ResumeBannerText.Build(jobNoTime, FixedNow);
            Assert.Equal(expectedDetailNoTime, detailNoTime);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prevLang);
        }
    }

    // XAML trims the text of a string element unless it says otherwise, which glued the
    // host onto the time ("4 minutes ago· from host") in the real window.
    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    [InlineData("zh-TW")]
    public void ResumeFromHostString_KeepsItsLeadingSpace(string culture)
    {
        var xaml = N_m3u8DL_RE_GUI.Tests.Fixtures.ProjectSource.ReadFile(
            System.IO.Path.Combine("Resources", "Languages", $"Strings.{culture}.xaml"));

        Assert.Contains("x:Key=\"Str_ResumeFromHost\" xml:space=\"preserve\"> ·", xaml);
    }
}
