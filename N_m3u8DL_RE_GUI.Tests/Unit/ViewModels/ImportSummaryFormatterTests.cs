#nullable enable
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class ImportSummaryFormatterTests
{
    [Theory]
    [InlineData("en-US", "Imported stream: 1 link, 3 header(s).")]
    [InlineData("zh-CN", "已导入流：1 个链接，3 个请求头。")]
    [InlineData("zh-TW", "已匯入串流：1 個連結，3 個請求頭。")]
    public void FormatStreamImport_WithoutQuality_ReturnsExpectedText(string culture, string expected)
    {
        var prev = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var result = ImportSummaryFormatter.FormatStreamImport(1, 3);
            Assert.Equal(expected, result);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prev);
        }
    }

    [Theory]
    [InlineData("en-US", "Imported stream: 1 link, 3 header(s) (Quality: 1080p).")]
    [InlineData("zh-CN", "已导入流：1 个链接，3 个请求头（画质：1080p）。")]
    [InlineData("zh-TW", "已匯入串流：1 個連結，3 個請求頭（畫質：1080p）。")]
    public void FormatStreamImport_WithQuality_ReturnsExpectedTextWithQuality(string culture, string expected)
    {
        var prev = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var result = ImportSummaryFormatter.FormatStreamImport(1, 3, "1080p");
            Assert.Equal(expected, result);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prev);
        }
    }

    [Fact]
    public void CountPastedLinks_SkipsBlankCommentAndInvalidLines()
    {
        Assert.Equal(0, ImportSummaryFormatter.CountPastedLinks(null));
        Assert.Equal(0, ImportSummaryFormatter.CountPastedLinks("   \r\n  "));
        Assert.Equal(3, ImportSummaryFormatter.CountPastedLinks(
            "https://example.com/a.m3u8\r\n   \r\n# comment\r\nnot a link at all\r\nhttps://example.com/b.m3u8\nhttps://example.com/c.mpd"));
    }

    [Theory]
    [InlineData("en-US", "Batch list: 12 links, run as one batch.")]
    [InlineData("zh-CN", "批量列表：共 12 个链接，作为一个批次运行。")]
    [InlineData("zh-TW", "批次列表：共 12 個連結，作為一個批次執行。")]
    public void FormatBatchImport_ReturnsExpectedText(string culture, string expected)
    {
        var prev = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var result = ImportSummaryFormatter.FormatBatchImport(12);
            Assert.Equal(expected, result);
        }
        finally
        {
            LanguageService.Default.SetLanguage(prev);
        }
    }
}
