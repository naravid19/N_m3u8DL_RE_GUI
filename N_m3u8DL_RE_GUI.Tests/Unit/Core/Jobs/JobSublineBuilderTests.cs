#nullable enable
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core.Jobs;

public class JobSublineBuilderTests
{
    [Theory]
    [InlineData("https://example.com/video.m3u8", "example.com · HLS")]
    [InlineData("https://cdn.example.com/live/master.m3u8", "cdn.example.com · HLS")]
    [InlineData("http://media.example.com/path/index.m3u", "media.example.com · HLS")]
    [InlineData("https://stream.example.com/UPPERCASE.M3U8", "stream.example.com · HLS")]
    public void Build_NormalHlsUrl_ReturnsHostAndHls(string url, string expected)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Engine);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("https://example.com/video.mpd", "example.com · DASH")]
    [InlineData("https://cdn.example.com/manifest.mpd", "cdn.example.com · DASH")]
    [InlineData("http://media.example.com/stream/index.MPD", "media.example.com · DASH")]
    public void Build_DashUrl_ReturnsHostAndDash(string url, string expected)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Engine);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("https://example.com/video.ism", "example.com · MSS")]
    [InlineData("https://cdn.example.com/video.ism/manifest", "cdn.example.com · MSS")]
    [InlineData("https://media.example.com/video.isml/Manifest", "media.example.com · MSS")]
    [InlineData("https://stream.example.com/video.ism/manifest(format=m3u8-aapl)", "stream.example.com · MSS")]
    public void Build_MssUrl_ReturnsHostAndMss(string url, string expected)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Engine);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("https://cdn.example.com/video.mp4", "cdn.example.com")]
    [InlineData("https://media.example.com/file.xyz", "media.example.com")]
    [InlineData("https://example.com/stream/noextension", "example.com")]
    public void Build_UnknownExtension_DegradesToHostOnly(string url, string expected)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Engine);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Build_UrlWithPortAndQuery_ExtractsCleanHostAndFormat()
    {
        var url = "https://cdn.example.com:8443/live/master.m3u8?token=xyz123&session=abc#heading";
        var result = JobSublineBuilder.Build(url, JobKind.Engine);

        Assert.Equal("cdn.example.com · HLS", result);
    }

    [Fact]
    public void Build_DashUrlWithPortAndQuery_ExtractsCleanHostAndFormat()
    {
        var url = "http://media.example.com:8080/manifest.mpd?auth=tok_abc&id=42";
        var result = JobSublineBuilder.Build(url, JobKind.Engine);

        Assert.Equal("media.example.com · DASH", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-valid-url")]
    [InlineData("http://")]
    [InlineData("htp:///broken")]
    public void Build_NullOrMalformedUrl_ReturnsEmpty(string? url)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Engine);
        Assert.Equal(string.Empty, result);
    }

    [Theory]
    [InlineData("https://player.example.com/v/12345", "player.example.com · Abyss player")]
    [InlineData("https://cdn.example.com/stream.m3u8", "cdn.example.com · Abyss player")]
    [InlineData(null, "Abyss player")]
    [InlineData("", "Abyss player")]
    [InlineData("   ", "Abyss player")]
    [InlineData("not-a-valid-url", "Abyss player")]
    public void Build_Abyss_AlwaysIncludesAbyssPlayerFormat(string? url, string expected)
    {
        var result = JobSublineBuilder.Build(url, JobKind.Abyss);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Build_BatchKindWithNullUrl_ReturnsEmpty()
    {
        var result = JobSublineBuilder.Build(null, JobKind.Batch);
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Build_CloudflareKindWithValidUrl_ReturnsHostAndFormat()
    {
        var result = JobSublineBuilder.Build("https://cf.example.com/video.mpd", JobKind.Cloudflare);
        Assert.Equal("cf.example.com · DASH", result);
    }

    [Fact]
    public void Build_DownloadJob_DerivesFromJobProperties()
    {
        var job = new DownloadJob("test-1", JobKind.Engine, "My Download", (_, _) => Task.FromResult(JobOutcome.Succeeded))
        {
            Options = new DownloadOptions { Input = "https://cdn.example.com/stream.m3u8" }
        };

        var result = JobSublineBuilder.Build(job);
        Assert.Equal("cdn.example.com · HLS", result);
    }

    [Fact]
    public void Build_DownloadJobWithNullOptions_ReturnsEmptyForEngine()
    {
        var job = new DownloadJob("test-2", JobKind.Engine, "No Options", (_, _) => Task.FromResult(JobOutcome.Succeeded));

        var result = JobSublineBuilder.Build(job);
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Build_DownloadJobWithNullOptions_ReturnsAbyssPlayerForAbyss()
    {
        var job = new DownloadJob("test-3", JobKind.Abyss, "Abyss Job", (_, _) => Task.FromResult(JobOutcome.Succeeded));

        var result = JobSublineBuilder.Build(job);
        Assert.Equal("Abyss player", result);
    }

    [Fact]
    public void Build_NullJob_ReturnsEmpty()
    {
        var result = JobSublineBuilder.Build((DownloadJob?)null);
        Assert.Equal(string.Empty, result);
    }
}
