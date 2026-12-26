#nullable enable
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class SidebarBadgeTests
{
    [Theory]
    [InlineData(0, 0, "")]
    [InlineData(2, 0, "2")]
    [InlineData(0, 1, "1")]
    [InlineData(2, 1, "3")]
    [InlineData(3, 96, "99")]
    [InlineData(3, 97, "99+")]
    public void FormatRailText_IsOneShortNumber(int running, int queued, string expected)
    {
        Assert.Equal(expected, SidebarBadge.FormatRailText(running, queued));
    }

    [Fact]
    public void FormatBadgeText_WhenZeroZero_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, SidebarBadge.FormatBadgeText(0, 0));
        Assert.False(SidebarBadge.HasBadge(0, 0));
    }

    [Fact]
    public void FormatBadgeText_WhenNegative_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, SidebarBadge.FormatBadgeText(-1, -2));
        Assert.False(SidebarBadge.HasBadge(-1, -2));
    }

    [Fact]
    public void FormatBadgeText_WhenRunningOnly_ReturnsRunningCount()
    {
        Assert.Equal("2", SidebarBadge.FormatBadgeText(2, 0));
        Assert.True(SidebarBadge.HasBadge(2, 0));
    }

    [Fact]
    public void FormatBadgeText_WhenQueuedOnly_ReturnsZeroDotQueued()
    {
        Assert.Equal("0 · 1", SidebarBadge.FormatBadgeText(0, 1));
        Assert.True(SidebarBadge.HasBadge(0, 1));
    }

    [Fact]
    public void FormatBadgeText_WhenBothRunningAndQueued_ReturnsDotSeparated()
    {
        Assert.Equal("3 · 1", SidebarBadge.FormatBadgeText(3, 1));
        Assert.True(SidebarBadge.HasBadge(3, 1));
    }

    [Fact]
    public void FormatAccessibleName_WhenZeroZero_ReturnsBaseName()
    {
        Assert.Equal("Downloads", SidebarBadge.FormatAccessibleName("Downloads", 0, 0));
    }

    [Fact]
    public void FormatAccessibleName_WhenRunningOnly_ReturnsRunningDescription()
    {
        LanguageService.Default.SetLanguage("en-US");
        Assert.Equal("Downloads, 2 running", SidebarBadge.FormatAccessibleName("Downloads", 2, 0));
    }

    [Fact]
    public void FormatAccessibleName_WhenQueuedOnly_ReturnsQueuedDescription()
    {
        LanguageService.Default.SetLanguage("en-US");
        Assert.Equal("Downloads, 1 queued", SidebarBadge.FormatAccessibleName("Downloads", 0, 1));
    }

    [Fact]
    public void FormatAccessibleName_WhenBoth_ReturnsBothDescription()
    {
        LanguageService.Default.SetLanguage("en-US");
        Assert.Equal("Downloads, 2 running, 1 queued", SidebarBadge.FormatAccessibleName("Downloads", 2, 1));
    }

    [Theory]
    [InlineData("en-US", "Downloads, 2 running, 1 queued")]
    [InlineData("zh-CN", "下载列表, 2 个运行中，1 个排队中")]
    [InlineData("zh-TW", "下載列表, 2 個執行中，1 個佇列中")]
    public void FormatAccessibleName_TranslatesAcrossLanguages(string culture, string expected)
    {
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var baseName = LanguageService.Default.GetString("Str_NavDownloads", "Downloads");
            var actual = SidebarBadge.FormatAccessibleName(baseName, 2, 1);
            Assert.Equal(expected, actual);
        }
        finally
        {
            LanguageService.Default.SetLanguage("en-US");
        }
    }
}
