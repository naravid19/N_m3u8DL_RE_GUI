#nullable enable
using System.IO;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

public class EngineDoctorParserTests
{
    [Fact]
    public void Parse_WithValidFixture_ReturnsExpectedReport()
    {
        var fixturePath = Path.Combine(ProjectSource.SolutionRoot(), "N_m3u8DL_RE_GUI.Tests", "Fixtures", "Doctor", "doctor-report.json");
        var json = File.ReadAllText(fixturePath);

        var report = EngineDoctorParser.Parse(json);

        Assert.NotNull(report);
        Assert.Equal("N_m3u8DL-RE 0.6.0 20260628", report!.Application);
        Assert.Equal("Microsoft Windows 10.0.26300", report.Os);
        Assert.Equal("X64", report.OsArchitecture);
        Assert.Equal("X64", report.ProcessArchitecture);
        Assert.Equal(".NET 9.0.7", report.Runtime);
        Assert.False(report.DynamicCodeSupported);
        Assert.Equal("en-US", report.Culture);
        Assert.Equal("en-US", report.UiLanguage);
        Assert.Equal(@"C:\Tools\N_m3u8DL-RE.exe", report.Executable);
        Assert.Equal(@"C:\Tools", report.WorkingDirectory);
        Assert.Equal(@"C:\Tools\config.conf", report.ConfigurationPath);
        Assert.True(report.ConfigurationEnabled);
        Assert.False(report.ConfigurationExists);

        Assert.NotNull(report.Tools);
        Assert.Equal(4, report.Tools.Count);

        var ffmpeg = report.Tools[0];
        Assert.Equal("ffmpeg", ffmpeg.Name);
        Assert.True(ffmpeg.Required);
        Assert.False(ffmpeg.Configured);
        Assert.Equal(@"C:\Tools\ffmpeg.exe", ffmpeg.Path);
        Assert.Equal("ok", ffmpeg.Status);
        Assert.Contains("ffmpeg version", ffmpeg.Version);
        Assert.Equal(0, ffmpeg.ExitCode);
        Assert.Null(ffmpeg.Detail);

        var mkvmerge = report.Tools[1];
        Assert.Equal("mkvmerge", mkvmerge.Name);
        Assert.False(mkvmerge.Required);
        Assert.Equal("missing", mkvmerge.Status);
        Assert.Null(mkvmerge.Path);
        Assert.Equal("Tool not found", mkvmerge.Detail);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("{ invalid json ")]
    [InlineData("42")]
    public void Parse_WithInvalidOrEmptyJson_ReturnsNull(string? json)
    {
        var report = EngineDoctorParser.Parse(json);
        Assert.Null(report);
    }

    [Fact]
    public void Parse_WithMissingToolsProperty_ReturnsEmptyToolsList()
    {
        var json = """
        {
          "application": "N_m3u8DL-RE 0.6.0",
          "os": "Windows"
        }
        """;

        var report = EngineDoctorParser.Parse(json);

        Assert.NotNull(report);
        Assert.Equal("N_m3u8DL-RE 0.6.0", report!.Application);
        Assert.NotNull(report.Tools);
        Assert.Empty(report.Tools);
    }
}
