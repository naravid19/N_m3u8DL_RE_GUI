#nullable enable
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class FormEssentialsTests
{
    public FormEssentialsTests() => LanguageService.Default.SetLanguage("en-US");

    // ---- RequestHeaderPreview ----

    [Fact]
    public void HeaderPreview_ShowsTheThreeNamedHeadersInOrder_AndCountsTheRest()
    {
        var (rows, more) = RequestHeaderPreview.Build(
            "Cookie: session=abc; theme=dark\nAccept: */*\nUser-Agent: Test/1.0\nReferer: https://example.com/page\nOrigin: https://example.com");

        Assert.Equal(["Referer", "User-Agent", "Cookie"], rows.Select(r => r.Name));
        Assert.Equal("https://example.com/page", rows[0].Value);
        Assert.Equal("Test/1.0", rows[1].Value);
        Assert.Equal("session=•••••••••••• (2 values)", rows[2].Value);
        Assert.Equal(2, more);
    }

    [Fact]
    public void HeaderPreview_NeverShowsACookieValue()
    {
        var (rows, _) = RequestHeaderPreview.Build("Cookie: token=SECRET123");

        var cookie = Assert.Single(rows);
        Assert.DoesNotContain("SECRET123", cookie.Value);
        Assert.Equal("token=•••••••••••• (1 value)", cookie.Value);
    }

    [Theory]
    [InlineData("a|b")]
    [InlineData("NoColonLine")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Cookie: ")]
    [InlineData("Cookie: ;;")]
    public void HeaderPreview_AcceptsAnyShape(string? text)
    {
        var (rows, more) = RequestHeaderPreview.Build(text);

        // None of these shapes holds a usable "Name: value" line except the cookie one.
        Assert.Equal(0, more);
        Assert.All(rows, r => Assert.Equal("Cookie", r.Name));
    }

    [Fact]
    public void HeaderPreview_DuplicateNames_GiveOneRow()
    {
        // HeaderParser keeps the last value, like the summary and the Cloudflare script.
        var (rows, more) = RequestHeaderPreview.Build("Referer: https://example.com/a\nReferer: https://example.com/b");

        var referer = Assert.Single(rows);
        Assert.Equal("https://example.com/b", referer.Value);
        Assert.Equal(0, more);
    }

    [Fact]
    public void HeaderPreview_PipeSeparatedLegacyText()
    {
        var (rows, more) = RequestHeaderPreview.Build("Referer: https://example.com/|Accept: */*");

        Assert.Equal("Referer", Assert.Single(rows).Name);
        Assert.Equal(1, more);
    }

    // ---- FormHelperText.Link ----

    [Theory]
    [InlineData("https://cdn.example.com/a/master.m3u8", 3, "HLS playlist (.m3u8) · 3 headers attached")]
    [InlineData("https://cdn.example.com/a/manifest.mpd", 0, "DASH manifest (.mpd)")]
    [InlineData("https://cdn.example.com/a/v.ism/manifest", 1, "Smooth Streaming manifest (.ism) · 1 header attached")]
    [InlineData("https://cdn.example.com/watch?v=1", 0, "Stream link")]
    [InlineData("", 2, "")]
    [InlineData("   ", 0, "")]
    [InlineData(null, 0, "")]
    public void LinkHelp(string? input, int headers, string expected)
    {
        Assert.Equal(expected, FormHelperText.Link(input, headers, fileExists: _ => false));
    }

    [Fact]
    public void LinkHelp_NeverAsksTheFileSystemAboutANetworkPath()
    {
        var asked = false;
        var help = FormHelperText.Link(@"\\server\share\a.m3u8", 0, fileExists: _ => asked = true);

        Assert.False(asked);
        Assert.Equal("HLS playlist (.m3u8)", help);
    }

    [Fact]
    public void LinkHelp_LocalFile()
    {
        Assert.Equal("Local file", FormHelperText.Link(@"D:\Videos\a.m3u8", 0, fileExists: p => p == @"D:\Videos\a.m3u8"));
    }

    // ---- FormHelperText.FreeSpace ----

    [Fact]
    public void FreeSpace_ReadsTheFolderDrive()
    {
        Assert.Equal("412.0 GB free", FormHelperText.FreeSpace(@"D:\Videos", root => root == @"D:\" ? 412L * 1024 * 1024 * 1024 : null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"relative\dir")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\videos")]
    [InlineData("Q:")]
    [InlineData(@"Q:\does\not\exist")]
    [InlineData("C:\\bad\0name")]
    public void FreeSpace_HidesWhenTheDriveCannotBeRead(string? folder)
    {
        Assert.Null(FormHelperText.FreeSpace(folder, root => root == @"Q:\" ? null : 1024L * 1024 * 1024));
    }

    [Fact]
    public void FreeSpace_RealDrive_NeverThrows()
    {
        // No fake: the real lookup on a drive that is almost certainly missing.
        Assert.Null(FormHelperText.FreeSpace(@"\\?\Volume{00000000-0000-0000-0000-000000000000}\x"));
        _ = FormHelperText.FreeSpace(System.IO.Path.GetTempPath());
    }

    // ---- FormHelperText.ErrorSummary ----

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "Fix 1 thing before this can start.")]
    [InlineData(3, "Fix 3 things before this can start.")]
    public void ErrorSummary(int count, string? expected)
    {
        Assert.Equal(expected, FormHelperText.ErrorSummary(count));
    }

    // ---- JobSublineBuilder.FormatOf ----

    [Theory]
    [InlineData("https://cdn.example.com/a.m3u8", "HLS")]
    [InlineData("https://cdn.example.com/a.mpd", "DASH")]
    [InlineData("https://cdn.example.com/a.isml/manifest", "MSS")]
    [InlineData("https://cdn.example.com/a", null)]
    [InlineData("not a url", null)]
    [InlineData(null, null)]
    public void FormatOf(string? url, string? expected)
    {
        Assert.Equal(expected, JobSublineBuilder.FormatOf(url));
    }
}
