#nullable enable
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

[Collection("LocalizationSharedState")]
public class ToolCheckRowMapperTests
{
    [Fact]
    public void Map_OkTool_ReturnsExpectedProperties()
    {
        // 1. ok tool (Required)
        var tool = new EngineDoctorTool(
            Name: "ffmpeg",
            Required: true,
            Configured: false,
            Path: @"C:\Tools\ffmpeg.exe",
            Status: "ok",
            Version: "7.1",
            ExitCode: 0,
            Detail: null
        );

        var row = ToolCheckRowMapper.Map(tool);

        Assert.Equal("ffmpeg", row.Name);
        Assert.Equal("Merges video and audio", row.WhyNeeded);
        Assert.True(row.Required);
        Assert.Equal("Required", row.TagText);
        Assert.Equal(ToolCheckResultKind.Found, row.ResultKind);
        Assert.Equal("Found", row.ResultWord);
        Assert.Equal("7.1", row.Version);
        Assert.Equal(@"C:\Tools\ffmpeg.exe", row.LocationText);
        Assert.True(row.IsPath);
    }

    [Fact]
    public void Map_MissingRequiredTool_ReturnsExpectedProperties()
    {
        // 2. missing Required tool
        var tool = new EngineDoctorTool(
            Name: "ffmpeg",
            Required: true,
            Configured: false,
            Path: null,
            Status: "missing",
            Version: null,
            ExitCode: null,
            Detail: "Tool not found"
        );

        var row = ToolCheckRowMapper.Map(tool);

        Assert.Equal("ffmpeg", row.Name);
        Assert.Equal("Merges video and audio", row.WhyNeeded);
        Assert.True(row.Required);
        Assert.Equal("Required", row.TagText);
        Assert.Equal(ToolCheckResultKind.MissingRequired, row.ResultKind);
        Assert.Equal("Not found", row.ResultWord);
        Assert.Equal("—", row.Version);
        Assert.Equal("Not found. Set its path in Settings, or put ffmpeg.exe next to this app.", row.LocationText);
        Assert.False(row.IsPath);
    }

    [Fact]
    public void Map_MissingOptionalTool_ReturnsExpectedProperties()
    {
        // 3. missing Optional tool
        var tool = new EngineDoctorTool(
            Name: "mkvmerge",
            Required: false,
            Configured: false,
            Path: null,
            Status: "missing",
            Version: null,
            ExitCode: null,
            Detail: "Tool not found"
        );

        var row = ToolCheckRowMapper.Map(tool);

        Assert.Equal("mkvmerge", row.Name);
        Assert.Equal("Alternative muxer", row.WhyNeeded);
        Assert.False(row.Required);
        Assert.Equal("Optional", row.TagText);
        Assert.Equal(ToolCheckResultKind.MissingOptional, row.ResultKind);
        Assert.Equal("Not found", row.ResultWord);
        Assert.Equal("—", row.Version);
        Assert.Equal("Not found. Only needed if you choose mkvmerge as the muxer.", row.LocationText);
        Assert.False(row.IsPath);
    }

    [Fact]
    public void Map_ErrorTool_ReturnsExpectedProperties()
    {
        // 4. error tool
        var tool = new EngineDoctorTool(
            Name: "mkvmerge",
            Required: false,
            Configured: false,
            Path: @"C:\Tools\mkvtoolnix\mkvmerge.exe",
            Status: "error",
            Version: null,
            ExitCode: 1,
            Detail: null
        );

        var row = ToolCheckRowMapper.Map(tool);

        Assert.Equal("mkvmerge", row.Name);
        Assert.Equal("Alternative muxer", row.WhyNeeded);
        Assert.False(row.Required);
        Assert.Equal("Optional", row.TagText);
        Assert.Equal(ToolCheckResultKind.Problem, row.ResultKind);
        Assert.Equal("Problem", row.ResultWord);
        Assert.Equal("—", row.Version);
        Assert.Equal(@"Found at C:\Tools\mkvtoolnix\mkvmerge.exe, but it did not run (exit code 1).", row.LocationText);
        Assert.False(row.IsPath);
    }

    [Fact]
    public void Map_OptionalMp4decryptAndShakaMissing_ReturnsPlainSentences()
    {
        var mp4 = new EngineDoctorTool("mp4decrypt", Required: false, Configured: false, Path: null, Status: "missing", Version: null, ExitCode: null, Detail: null);
        var shaka = new EngineDoctorTool("shaka-packager", Required: false, Configured: false, Path: null, Status: "missing", Version: null, ExitCode: null, Detail: null);

        var mp4Row = ToolCheckRowMapper.Map(mp4);
        var shakaRow = ToolCheckRowMapper.Map(shaka);

        Assert.Equal("Not found. Only needed if you choose it as the decryption engine.", mp4Row.LocationText);
        Assert.Equal("Decrypts protected streams", mp4Row.WhyNeeded);
        Assert.Equal("Not found. Only needed if you choose it as the decryption engine.", shakaRow.LocationText);
        Assert.Equal("Alternative decryption tool", shakaRow.WhyNeeded);
    }

    // The default localizer falls back to the English text, so a mistyped key would still pass the
    // tests above. Echoing the key proves each row asks for the key the dictionaries define.
    [Fact]
    public void Map_AsksTheLocalizerForTheDocumentedKeys()
    {
        var missingRequired = new EngineDoctorTool("ffmpeg", true, false, null, "missing", null, null, null);
        var error = new EngineDoctorTool("mkvmerge", false, false, @"C:\Tools\mkvmerge.exe", "error", null, 1, null);
        var ok = new EngineDoctorTool("mp4decrypt", false, false, @"C:\Tools\mp4decrypt.exe", "ok", "1.6.0", 0, null);
        Func<string, string, string> echo = (key, _) => key;

        var m = ToolCheckRowMapper.Map(missingRequired, echo);
        Assert.Equal("Str_DoctorRequired", m.TagText);
        Assert.Equal("Str_DoctorStatusNotFound", m.ResultWord);
        Assert.Equal("Str_DoctorWhyFfmpeg", m.WhyNeeded);
        Assert.Equal("Str_DoctorWhereFfmpegMissing", m.LocationText);

        var e = ToolCheckRowMapper.Map(error, echo);
        Assert.Equal("Str_DoctorOptional", e.TagText);
        Assert.Equal("Str_DoctorStatusProblem", e.ResultWord);

        var o = ToolCheckRowMapper.Map(ok, echo);
        Assert.Equal("Str_DoctorStatusFound", o.ResultWord);
        Assert.Equal("Str_DoctorWhyMp4decrypt", o.WhyNeeded);
    }

    [Theory]
    [InlineData("7.1", "7.1")]
    [InlineData("ffmpeg version 7.1 Copyright (c) 2000-2026 the FFmpeg developers", "7.1")]
    [InlineData("ffmpeg version 2026-07-30-git-abc-build\nbuilt with gcc", "2026-07-30-git-abc-build")]
    [InlineData("v1.6.0 (build 3)", "v1.6.0")]
    public void Map_LongVersionBannerIsReducedToTheVersionNumber(string raw, string expected)
    {
        var tool = new EngineDoctorTool("ffmpeg", true, false, @"C:\Tools\ffmpeg.exe", "ok", raw, 0, null);

        Assert.Equal(expected, ToolCheckRowMapper.Map(tool).Version);
    }

    [Fact]
    public void Row_ToString_NamesTheToolAndItsResultForScreenReaders()
    {
        var tool = new EngineDoctorTool("mkvmerge", false, false, null, "missing", null, null, null);

        var text = ToolCheckRowMapper.Map(tool).ToString();

        Assert.StartsWith("mkvmerge, Optional, Not found", text);
        Assert.DoesNotContain("ToolCheckRowItem", text);
    }

    [Fact]
    public void Map_ErrorToolWithoutPathOrDetail_SaysSomethingWentWrongInsteadOfBlank()
    {
        var tool = new EngineDoctorTool("shaka-packager", false, false, null, "error", null, null, null);

        var row = ToolCheckRowMapper.Map(tool);

        Assert.Equal(ToolCheckResultKind.Problem, row.ResultKind);
        Assert.Equal("An error occurred while probing this tool.", row.LocationText);
        Assert.True(row.IsAlarm);
    }
}
