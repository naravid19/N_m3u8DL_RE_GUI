#nullable enable
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Integration;

/// <summary>
/// URL validation and command-line tests for two stream shapes. No network:
/// 1. Cloudflare-protected CDN Stream: https://cdn.example.com/00000000-0000-4000-8000-000000000000/360p/video.m3u8
///    with Referrer: https://www.example.org/
/// 2. Open M3U8 Stream: https://cdn.example.com:8443/vid/sample/video.mp4/playlist.m3u8
/// </summary>
public class LiveStreamValidationTests
{
    [Fact]
    public void InputValidation_CdnCloudflareUrl_ShouldBeRecognizedAsValidHttpUrl()
    {
        Assert.True(InputValidation.IsHttpUrl(TestConstants.CfStreamUrl));
        Assert.True(InputValidation.IsLikelyValidInput(TestConstants.CfStreamUrl));
    }

    [Fact]
    public void InputValidation_OpenM3u8Url_ShouldBeRecognizedAsValidHttpUrl()
    {
        Assert.True(InputValidation.IsHttpUrl(TestConstants.NormalM3u8Url));
        Assert.True(InputValidation.IsLikelyValidInput(TestConstants.NormalM3u8Url));
    }

    [Fact]
    public void ArgsBuilder_CdnWithReferrerHeader_ShouldFormatCommandLineCorrectly()
    {
        var options = new DownloadOptions
        {
            Input = TestConstants.CfStreamUrl,
            Headers = $"Referer: {TestConstants.CfReferrerUrl}",
            SaveName = "Stream_360p",
            SaveDir = @"C:\Downloads"
        };

        var args = ArgsBuilder.Build(options);

        Assert.Contains($"\"{TestConstants.CfStreamUrl}\"", args);
        Assert.Contains("-H \"Referer: https://www.example.org/\"", args);
        Assert.Contains("--save-name \"Stream_360p\"", args);
    }

    [Fact]
    public void ArgsBuilder_OpenM3u8Url_ShouldFormatCommandLineCorrectly()
    {
        var options = new DownloadOptions
        {
            Input = TestConstants.NormalM3u8Url,
            SaveName = "Open_Stream",
            SaveDir = @"C:\Downloads"
        };

        var args = ArgsBuilder.Build(options);

        Assert.Contains($"\"{TestConstants.NormalM3u8Url}\"", args);
        Assert.Contains("--save-name \"Open_Stream\"", args);
    }
}
