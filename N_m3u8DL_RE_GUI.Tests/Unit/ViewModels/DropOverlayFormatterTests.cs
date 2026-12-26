#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class DropOverlayFormatterTests
{
    [Fact]
    public void FormatHoverStatus_NullOrEmpty_ReturnsHint()
    {
        LanguageService.Default.SetLanguage("en-US");

        var empty = DropOverlayFormatter.FormatHoverStatus(null);
        Assert.Contains("Drop files here", empty);

        var emptyArray = DropOverlayFormatter.FormatHoverStatus(Array.Empty<string>());
        Assert.Contains("Drop files here", emptyArray);
    }

    [Fact]
    public void FormatHoverStatus_SingleValidTypes_ReturnsExpectedDestinations()
    {
        LanguageService.Default.SetLanguage("en-US");
        var tempDir = Directory.CreateTempSubdirectory("drop-overlay-fmt");
        try
        {
            var m3u8 = Path.Combine(tempDir.FullName, "video.m3u8");
            var txt = Path.Combine(tempDir.FullName, "list.txt");
            var har = Path.Combine(tempDir.FullName, "capture.har");
            var png = Path.Combine(tempDir.FullName, "photo.png");

            File.WriteAllText(m3u8, "");
            File.WriteAllText(txt, "");
            File.WriteAllText(har, "{}");
            File.WriteAllText(png, "");

            var m3u8Status = DropOverlayFormatter.FormatHoverStatus(new[] { m3u8 });
            Assert.Contains("Destination:", m3u8Status);
            Assert.Contains("video.m3u8", m3u8Status);
            Assert.Contains("link", m3u8Status);

            var txtStatus = DropOverlayFormatter.FormatHoverStatus(new[] { txt });
            Assert.Contains("Destination:", txtStatus);
            Assert.Contains("list.txt", txtStatus);
            Assert.Contains("batch list", txtStatus);

            var harStatus = DropOverlayFormatter.FormatHoverStatus(new[] { har });
            Assert.Contains("Destination:", harStatus);
            Assert.Contains("capture.har", harStatus);
            Assert.Contains("streams", harStatus);

            var pngStatus = DropOverlayFormatter.FormatHoverStatus(new[] { png });
            Assert.Equal("This file type is ignored", pngStatus);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void FormatHoverStatus_MultipleFiles_NamesFirstFileAndCount()
    {
        LanguageService.Default.SetLanguage("en-US");
        var tempDir = Directory.CreateTempSubdirectory("drop-overlay-multi");
        try
        {
            var m3u8 = Path.Combine(tempDir.FullName, "stream.m3u8");
            var mpd = Path.Combine(tempDir.FullName, "stream.mpd");
            var exe = Path.Combine(tempDir.FullName, "app.exe");
            var txt = Path.Combine(tempDir.FullName, "other.txt");

            File.WriteAllText(m3u8, "");
            File.WriteAllText(mpd, "");
            File.WriteAllText(exe, "");
            File.WriteAllText(txt, "");

            var validMulti = DropOverlayFormatter.FormatHoverStatus(new[] { m3u8, mpd });
            Assert.Contains("first file (stream.m3u8)", validMulti);
            Assert.Contains("2 files dropped", validMulti);

            var ignoredMulti = DropOverlayFormatter.FormatHoverStatus(new[] { exe, txt });
            Assert.Contains("This file type is ignored", ignoredMulti);
            Assert.Contains("2 files dropped", ignoredMulti);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }
}
