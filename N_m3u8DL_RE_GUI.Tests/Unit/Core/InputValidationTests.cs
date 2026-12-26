#nullable enable
using System.IO;
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class InputValidationTests
{
    [Theory]
    [InlineData("http://example.com/a.m3u8", true)]
    [InlineData("https://example.com/a.m3u8", true)]
    [InlineData("HTTP://example.com/a.m3u8", true)]
    [InlineData("https://192.168.1.1:8080/stream.m3u8?token=xyz", true)]
    [InlineData("http://localhost:3000/video.mpd", true)]
    [InlineData("C:\\videos\\a.m3u8", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsHttpUrl_ShouldMatchExpectedProtocolRules(string? input, bool expected)
    {
        Assert.Equal(expected, InputValidation.IsHttpUrl(input));
    }

    [Theory]
    [InlineData("http://")]
    [InlineData("https:///")]
    [InlineData("ftp://example.com/video.m3u8")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/videos/video.m3u8")]
    [InlineData("https://?query-only")]
    public void IsHttpUrl_RejectsInvalidAbsoluteUrls(string value)
    {
        Assert.False(InputValidation.IsHttpUrl(value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("HTTP://proxy.local:8888")]
    [InlineData("socks5://127.0.0.1:1080")]
    [InlineData("socks5://user:pass@127.0.0.1:1080")]
    public void IsValidProxy_ShouldAcceptSupportedValues(string? proxy)
    {
        Assert.True(InputValidation.IsValidProxy(proxy));
    }

    [Theory]
    [InlineData("https://proxy.local:8080")]
    [InlineData("ftp://proxy.local:21")]
    [InlineData("127.0.0.1:7890")]
    public void IsValidProxy_ShouldRejectUnsupportedValues(string proxy)
    {
        Assert.False(InputValidation.IsValidProxy(proxy));
    }

    [Fact]
    public void IsLikelyValidInput_ShouldAcceptHttpAndHttps()
    {
        Assert.True(InputValidation.IsLikelyValidInput("http://example.com/a.m3u8"));
        Assert.True(InputValidation.IsLikelyValidInput("https://example.com/a.m3u8"));
    }

    [Fact]
    public void IsLikelyValidInput_ShouldAcceptExistingFileAndDirectory()
    {
        var tempDir = Directory.CreateTempSubdirectory("input-validation");
        var tempFile = Path.Combine(tempDir.FullName, "list.txt");
        File.WriteAllText(tempFile, "https://example.com");
        try
        {
            Assert.True(InputValidation.IsLikelyValidInput(tempFile));
            Assert.True(InputValidation.IsLikelyValidInput(tempDir.FullName));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void IsLikelyValidInput_ShouldRejectUnknownLocalPath()
    {
        Assert.False(InputValidation.IsLikelyValidInput(@"C:\this\path\should\not\exist\__test__"));
    }

    [Theory]
    [InlineData("https://example.com/video.m3u8", true)]
    [InlineData("http://example.com/manifest", true)]
    [InlineData("C:\\input\\list.m3u8", true)]
    [InlineData("C:\\input\\list.txt", true)]
    [InlineData("C:\\input\\list.json", true)]
    [InlineData("C:\\input\\list.mpd", true)]
    [InlineData("C:\\input\\list.srt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSupportedStartupInputArgument_ShouldMatchSupportedInputs(string? argument, bool expected)
    {
        Assert.Equal(expected, InputValidation.IsSupportedStartupInputArgument(argument));
    }

    [Fact]
    public void ExtractFirstUrl_ShouldReturnFirstHttpOrHttps()
    {
        const string text = "prefix https://example.com/a.m3u8 and http://example.org/b.mpd";
        Assert.Equal("https://example.com/a.m3u8", InputValidation.ExtractFirstUrl(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no links here")]
    [InlineData("ftp://example.com/file")]
    [InlineData(null)]
    public void ExtractFirstUrl_ShouldReturnEmpty_WhenNoSupportedUrl(string? text)
    {
        Assert.Equal(string.Empty, InputValidation.ExtractFirstUrl(text));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("0,2-4", true)]
    [InlineData("1-1", true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)]
    [InlineData("4-2", false)]
    [InlineData("a", false)]
    [InlineData("1,,2", false)]
    [InlineData("-1", false)]
    [InlineData("1-", false)]
    [InlineData(",1", false)]
    [InlineData("1,", false)]
    [InlineData("0, 2-4", true)]
    [InlineData(" 0 , 2-4 ", true)]
    [InlineData("1 - 3", false)]
    [InlineData("0-100000", true)]
    [InlineData("0-100001", false)]
    [InlineData("9223372036854775807", true)]
    [InlineData("9223372036854775808", false)]
    public void IsValidVodPartIds_ShouldValidateGrammar(string? input, bool expected)
    {
        Assert.Equal(expected, InputValidation.IsValidVodPartIds(input));
    }

    [Theory]
    [InlineData("01:00:00", true)]
    [InlineData("2026-10-10T21:00:00+08:00", true)]
    [InlineData("2026-10-10 21:00:00", true)]
    [InlineData("2026-10-10T21:00:00Z", true)]
    [InlineData("2026-10-10T21:00:00", true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)]
    [InlineData("00:00:00", false)]
    [InlineData("01:60:00", false)]
    [InlineData("1h", false)]
    [InlineData("2026-10-10", false)]
    public void IsValidLiveCatchup_ShouldValidateGrammar(string? input, bool expected)
    {
        Assert.Equal(expected, InputValidation.IsValidLiveCatchup(input));
    }
}
