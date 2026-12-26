#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class DropRouterTests
{
    [Theory]
    [InlineData(".m3u8", DropDestination.OpenAsLink)]
    [InlineData(".mpd", DropDestination.OpenAsLink)]
    [InlineData(".ism", DropDestination.OpenAsLink)]
    [InlineData(".m3u", DropDestination.OpenAsLink)]
    [InlineData(".json", DropDestination.OpenAsLink)]
    [InlineData(".xml", DropDestination.OpenAsLink)]
    [InlineData(".txt", DropDestination.BatchList)]
    [InlineData(".har", DropDestination.HarList)]
    [InlineData(".png", DropDestination.Ignored)]
    [InlineData(".exe", DropDestination.Ignored)]
    [InlineData(".mp4", DropDestination.Ignored)]
    [InlineData("", DropDestination.Ignored)]
    public void Classify_ShouldClassifyFileByExtension(string ext, DropDestination expected)
    {
        var tempDir = Directory.CreateTempSubdirectory("drop-router-test");
        var fileName = string.IsNullOrEmpty(ext) ? "sample_no_ext" : "sample" + ext;
        var filePath = Path.Combine(tempDir.FullName, fileName);
        File.WriteAllText(filePath, "{}");

        try
        {
            Assert.Equal(expected, DropRouter.Classify(filePath));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(".M3U8", DropDestination.OpenAsLink)]
    [InlineData(".MPD", DropDestination.OpenAsLink)]
    [InlineData(".ISM", DropDestination.OpenAsLink)]
    [InlineData(".TXT", DropDestination.BatchList)]
    [InlineData(".HAR", DropDestination.HarList)]
    [InlineData(".JSON", DropDestination.OpenAsLink)]
    [InlineData(".XML", DropDestination.OpenAsLink)]
    public void Classify_ShouldBeCaseInsensitive(string ext, DropDestination expected)
    {
        var tempDir = Directory.CreateTempSubdirectory("drop-router-case-test");
        var filePath = Path.Combine(tempDir.FullName, "sample" + ext);
        File.WriteAllText(filePath, "{}");

        try
        {
            Assert.Equal(expected, DropRouter.Classify(filePath));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Classify_Directory_ShouldBeOpenAsLink()
    {
        var tempDir = Directory.CreateTempSubdirectory("drop-router-dir-test");
        try
        {
            Assert.Equal(DropDestination.OpenAsLink, DropRouter.Classify(tempDir.FullName));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Classify_NullOrWhitespace_ShouldBeIgnored(string? path)
    {
        Assert.Equal(DropDestination.Ignored, DropRouter.Classify(path));
    }

    [Fact]
    public void Classify_MissingFile_ShouldBeIgnored()
    {
        var missingM3u8 = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.m3u8");
        var missingTxt = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.txt");
        var missingHar = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.har");

        Assert.Equal(DropDestination.Ignored, DropRouter.Classify(missingM3u8));
        Assert.Equal(DropDestination.Ignored, DropRouter.Classify(missingTxt));
        Assert.Equal(DropDestination.Ignored, DropRouter.Classify(missingHar));
    }
}
