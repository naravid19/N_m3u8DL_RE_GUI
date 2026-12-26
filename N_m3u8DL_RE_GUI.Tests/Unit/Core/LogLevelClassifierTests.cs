#nullable enable
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class LogLevelClassifierTests
{
    [Theory]
    [InlineData("00:04:53.149 WARN : x", LogLevel.Warn)]
    [InlineData("00:04:53.149 INFO : x", LogLevel.Info)]
    [InlineData("00:04:53.149 ERROR : x", LogLevel.Error)]
    [InlineData("00:04:53.149 EXTRA : x", LogLevel.Debug)]
    [InlineData("00:04:53.149 DEBUG : x", LogLevel.Debug)]
    [InlineData("22:36:19.034 ERROR: Failed", LogLevel.Error)]
    [InlineData("Vid 1080p ... 45%", LogLevel.Other)]
    [InlineData("Aud 128kbps ... 45%", LogLevel.Other)]
    [InlineData("Sub English ... 45%", LogLevel.Other)]
    [InlineData("… 3 repeated lines suppressed", LogLevel.Debug)]
    [InlineData("Starting download...", LogLevel.Other)]
    [InlineData("Download failed: timeout", LogLevel.Error)]
    [InlineData("Command: ...", LogLevel.Other)]
    [InlineData("abc 00:04:53.149 ERROR : x", LogLevel.Error)]
    [InlineData("abc 00:04:53.149 WARN : x", LogLevel.Other)]
    [InlineData("abc 00:04:53.149 INFO : x", LogLevel.Other)]
    [InlineData("", LogLevel.Other)]
    [InlineData("   ", LogLevel.Other)]
    [InlineData(null, LogLevel.Other)]
    [InlineData("File not found on remote", LogLevel.Error)]
    [InlineData("An error occurred during fetch", LogLevel.Error)]
    public void Classify_ShouldReturnExpectedLogLevel(string? line, LogLevel expected)
    {
        var actual = LogLevelClassifier.Classify(line);
        Assert.Equal(expected, actual);
    }
}
