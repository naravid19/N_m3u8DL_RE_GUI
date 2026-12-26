#nullable enable
using System.IO;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class NewDownloadValidationTests
{
    public NewDownloadValidationTests()
    {
        LanguageService.Default.SetLanguage("en-US");
    }

    [Theory]
    [InlineData("not a valid link")]
    [InlineData("htp://bad-scheme")]
    [InlineData("ftp://example.com/video.mp4")]
    public void ValidateLink_InvalidLink_ReturnsErrorMessage(string link)
    {
        Assert.Equal(LanguageService.Default.GetString("Str_ErrorLinkInvalid"), NewDownloadValidation.ValidateLink(link));
    }

    [Theory]
    [InlineData("https://example.com/live/master.m3u8")]
    [InlineData("http://example.com/video.mpd")]
    [InlineData("https://cdn.example.com/stream.m3u8")]
    public void ValidateLink_ValidLink_ReturnsNull(string link)
    {
        Assert.Null(NewDownloadValidation.ValidateLink(link));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateLink_Empty_IsAnErrorOnlyWhenNotAllowed(string? link)
    {
        Assert.Equal(LanguageService.Default.GetString("Str_ErrorLinkEmpty"), NewDownloadValidation.ValidateLink(link));
        Assert.Null(NewDownloadValidation.ValidateLink(link, allowEmpty: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateSaveFolder_Empty_IsValidBecauseStartUsesTheWorkingFolder(string? folder)
    {
        Assert.Null(NewDownloadValidation.ValidateSaveFolder(folder));
        Assert.Null(NewDownloadValidation.SaveFolderNotice(folder));
    }

    [Theory]
    [InlineData("C:\\bad|dir")]
    [InlineData("C:\\videos\\what?")]
    [InlineData("C:\\videos\\*")]
    public void ValidateSaveFolder_BadCharacters_ReturnsInvalidMessage(string folder)
    {
        Assert.Equal(LanguageService.Default.GetString("Str_ErrorSaveFolderInvalid"), NewDownloadValidation.ValidateSaveFolder(folder));
        Assert.Null(NewDownloadValidation.SaveFolderNotice(folder));
    }

    [Fact]
    public void SaveFolderNotice_ExistingFolder_ReturnsNull()
    {
        var folder = Path.GetTempPath();
        Assert.Null(NewDownloadValidation.ValidateSaveFolder(folder));
        Assert.Null(NewDownloadValidation.SaveFolderNotice(folder));
    }

    [Fact]
    public void SaveFolderNotice_FolderNotOnDisk_ReturnsNotFoundMessage_NotAnError()
    {
        var folder = Path.Combine(Path.GetTempPath(), "no-such-folder-" + Path.GetRandomFileName());

        Assert.Null(NewDownloadValidation.ValidateSaveFolder(folder));
        Assert.Equal(LanguageService.Default.GetString("Str_SaveFolderNotFound"), NewDownloadValidation.SaveFolderNotice(folder));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("01:00:00")]
    [InlineData("2026-10-10T21:00:00+08:00")]
    public void ValidateLiveCatchup_EmptyOrValid_ReturnsNull(string? catchup)
    {
        Assert.Null(NewDownloadValidation.ValidateLiveCatchup(catchup));
    }

    [Theory]
    [InlineData("not-a-timespan")]
    [InlineData("25:99:99x")]
    public void ValidateLiveCatchup_Invalid_ReturnsInvalidMessage(string catchup)
    {
        Assert.Equal(LanguageService.Default.GetString("Str_InvalidLiveCatchupMsg"), NewDownloadValidation.ValidateLiveCatchup(catchup));
    }
}
