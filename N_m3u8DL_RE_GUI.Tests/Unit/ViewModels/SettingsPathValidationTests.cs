#nullable enable
using System;
using System.IO;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class SettingsPathValidationTests
{
    public SettingsPathValidationTests()
    {
        LanguageService.Default.SetLanguage("en-US");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateEnginePath_EmptyOrNull_ReturnsMissingMessage(string? input)
    {
        var msg = SettingsPathValidation.ValidateEnginePath(input);
        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_EnginePathMissing"), msg);
    }

    [Fact]
    public void ValidateEnginePath_WhenPathIsDirectory_ReturnsPathIsDirectoryMessage()
    {
        var msg = SettingsPathValidation.ValidateEnginePath(
            @"C:\Tools\Folder",
            fileExists: _ => false,
            directoryExists: p => p == @"C:\Tools\Folder");

        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_PathIsDirectory"), msg);
    }

    [Fact]
    public void ValidateEnginePath_WhenFileNotFound_ReturnsNotFoundMessage()
    {
        var msg = SettingsPathValidation.ValidateEnginePath(
            @"C:\Nonexistent\N_m3u8DL-RE.exe",
            fileExists: _ => false,
            directoryExists: _ => false);

        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_EnginePathNotFoundAtPath"), msg);
    }

    [Fact]
    public void ValidateEnginePath_WhenFileExists_ReturnsNull()
    {
        var msg = SettingsPathValidation.ValidateEnginePath(
            @"C:\Tools\N_m3u8DL-RE.exe",
            fileExists: p => p == @"C:\Tools\N_m3u8DL-RE.exe",
            directoryExists: _ => false);

        Assert.Null(msg);
    }

    [Fact]
    public void ValidateFFmpegPath_EmptyAndFoundNextToAppOrPath_ReturnsNull()
    {
        var msg = SettingsPathValidation.ValidateFFmpegPath(
            "",
            fileExists: p => p.Contains("ffmpeg.exe"),
            directoryExists: _ => false,
            isOnPath: _ => false);

        Assert.Null(msg);

        var msgFromPath = SettingsPathValidation.ValidateFFmpegPath(
            null,
            fileExists: _ => false,
            directoryExists: _ => false,
            isOnPath: _ => true);

        Assert.Null(msgFromPath);
    }

    [Fact]
    public void ValidateFFmpegPath_EmptyAndNotFoundAnywhere_ReturnsMissingMessage()
    {
        var msg = SettingsPathValidation.ValidateFFmpegPath(
            "",
            fileExists: _ => false,
            directoryExists: _ => false,
            isOnPath: _ => false);

        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_FFmpegPathMissing"), msg);
    }

    [Fact]
    public void ValidateFFmpegPath_WhenPathIsDirectory_ReturnsPathIsDirectoryMessage()
    {
        var msg = SettingsPathValidation.ValidateFFmpegPath(
            @"C:\ffmpeg_dir",
            fileExists: _ => false,
            directoryExists: p => p == @"C:\ffmpeg_dir",
            isOnPath: _ => false);

        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_PathIsDirectory"), msg);
    }

    [Fact]
    public void ValidateFFmpegPath_WhenSpecifiedFileExists_ReturnsNull()
    {
        var msg = SettingsPathValidation.ValidateFFmpegPath(
            @"C:\Custom\ffmpeg.exe",
            fileExists: p => p == @"C:\Custom\ffmpeg.exe",
            directoryExists: _ => false,
            isOnPath: _ => false);

        Assert.Null(msg);
    }

    [Fact]
    public void ValidateFFmpegPath_WhenSpecifiedFileNotFound_ReturnsMissingMessage()
    {
        var msg = SettingsPathValidation.ValidateFFmpegPath(
            @"C:\Custom\missing_ffmpeg.exe",
            fileExists: _ => false,
            directoryExists: _ => false,
            isOnPath: _ => false);

        Assert.NotNull(msg);
        Assert.Equal(LanguageService.Default.GetString("Str_FFmpegPathMissing"), msg);
    }
}
