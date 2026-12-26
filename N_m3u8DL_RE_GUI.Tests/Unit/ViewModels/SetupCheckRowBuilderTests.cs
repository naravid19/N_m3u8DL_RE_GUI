#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class SetupCheckRowBuilderTests
{
    [Fact]
    public void BuildRows_EnginePresent_ReturnsFound()
    {
        var rows = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true,
            isFFmpegPresent: true,
            isBridgeOn: true);

        var engine = rows.First(r => r.Name == "N_m3u8DL-RE");
        Assert.Equal(ToolCheckResultKind.Found, engine.ResultKind);
        Assert.Equal("Found", engine.ResultWord);
        Assert.True(engine.Required);
        Assert.False(engine.IsAlarm);
        // No version or location on a setup row: the accessible name must not announce a dash and nothing
        Assert.Equal("N_m3u8DL-RE, Required, Found", engine.AccessibleName);
    }

    [Fact]
    public void BuildRows_EngineMissing_ReturnsMissingRequired_RedKind()
    {
        var rows = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: false,
            isFFmpegPresent: true,
            isBridgeOn: true);

        var engine = rows.First(r => r.Name == "N_m3u8DL-RE");
        Assert.Equal(ToolCheckResultKind.MissingRequired, engine.ResultKind);
        Assert.Equal("Not found", engine.ResultWord);
        Assert.True(engine.Required);
        Assert.True(engine.IsAlarm); // Red kind / alarm state
        Assert.Equal("N_m3u8DL-RE, Required, Not found", engine.AccessibleName);
    }

    [Fact]
    public void BuildRows_OptionalToolsMissing_ReturnsMissingOptional_NeverProblemOrAlarm()
    {
        var doctorTools = new List<EngineDoctorTool>
        {
            new("mkvmerge", false, false, null, "missing", null, null, null),
            new("mp4decrypt", false, false, null, "missing", null, null, null),
            new("shaka-packager", false, false, null, "error", null, 1, "failed")
        };
        var report = new EngineDoctorReport(
            Application: "N_m3u8DL-RE",
            Os: "Windows",
            OsArchitecture: "X64",
            ProcessArchitecture: "X64",
            Runtime: ".NET",
            DynamicCodeSupported: true,
            Culture: "en-US",
            UiLanguage: "en-US",
            Executable: @"C:\bin\N_m3u8DL-RE.exe",
            WorkingDirectory: @"C:\bin",
            ConfigurationPath: null,
            ConfigurationEnabled: false,
            ConfigurationExists: false,
            Tools: doctorTools);
        var lastDoctorResult = new EngineDoctorResult(EngineDoctorStatus.Success, report);

        var rows = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true,
            isFFmpegPresent: false,
            isBridgeOn: false,
            lastDoctorResult: lastDoctorResult);

        // ffmpeg is Required in the engine's own Tool Check, so unlike the optional tools it is red when missing
        var ffmpeg = rows.First(r => r.Name == "ffmpeg");
        Assert.Equal(ToolCheckResultKind.MissingRequired, ffmpeg.ResultKind);
        Assert.Equal("Not found", ffmpeg.ResultWord);
        Assert.True(ffmpeg.Required);
        Assert.True(ffmpeg.IsAlarm);

        // Stream Bridge off
        var bridge = rows.First(r => r.Name == "Stream Bridge");
        Assert.Equal(ToolCheckResultKind.MissingOptional, bridge.ResultKind);
        Assert.Equal("Not found", bridge.ResultWord);
        Assert.False(bridge.Required);
        Assert.False(bridge.IsAlarm);

        // mkvmerge missing from doctor
        var mkv = rows.First(r => r.Name == "mkvmerge");
        Assert.Equal(ToolCheckResultKind.MissingOptional, mkv.ResultKind);
        Assert.Equal("Not found", mkv.ResultWord);
        Assert.False(mkv.Required);
        Assert.False(mkv.IsAlarm);

        // shaka-packager errored in doctor, but optional tools must NEVER show as problem/alarm in setup rows
        var shaka = rows.First(r => r.Name == "shaka-packager");
        Assert.Equal(ToolCheckResultKind.MissingOptional, shaka.ResultKind);
        Assert.Equal("Not found", shaka.ResultWord);
        Assert.False(shaka.Required);
        Assert.False(shaka.IsAlarm);
    }

    [Fact]
    public void BuildRows_NoToolCheckResult_OptionalToolsSayNotCheckedYet()
    {
        var rows = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true,
            isFFmpegPresent: true,
            isBridgeOn: true,
            lastDoctorResult: null);

        var mkv = rows.First(r => r.Name == "mkvmerge");
        var mp4 = rows.First(r => r.Name == "mp4decrypt");
        var shaka = rows.First(r => r.Name == "shaka-packager");

        Assert.Equal(ToolCheckResultKind.NotChecked, mkv.ResultKind);
        Assert.Equal("Not checked yet", mkv.ResultWord);
        Assert.False(mkv.IsAlarm);

        Assert.Equal(ToolCheckResultKind.NotChecked, mp4.ResultKind);
        Assert.Equal("Not checked yet", mp4.ResultWord);
        Assert.False(mp4.IsAlarm);

        Assert.Equal(ToolCheckResultKind.NotChecked, shaka.ResultKind);
        Assert.Equal("Not checked yet", shaka.ResultWord);
        Assert.False(shaka.IsAlarm);
    }

    private static EngineDoctorResult DoctorResultWith(params EngineDoctorTool[] tools)
    {
        var report = new EngineDoctorReport(
            Application: "N_m3u8DL-RE",
            Os: "Windows",
            OsArchitecture: "X64",
            ProcessArchitecture: "X64",
            Runtime: ".NET",
            DynamicCodeSupported: true,
            Culture: "en-US",
            UiLanguage: "en-US",
            Executable: @"C:\bin\N_m3u8DL-RE.exe",
            WorkingDirectory: @"C:\bin",
            ConfigurationPath: null,
            ConfigurationEnabled: false,
            ConfigurationExists: false,
            Tools: tools.ToList());
        return new EngineDoctorResult(EngineDoctorStatus.Success, report);
    }

    [Fact]
    public void BuildRows_FfmpegFollowsTheEnginesOwnToolCheckWhenOneExists()
    {
        // The engine also finds ffmpeg next to itself, which the path check cannot see.
        var foundByEngine = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true, isFFmpegPresent: false, isBridgeOn: true,
            lastDoctorResult: DoctorResultWith(new EngineDoctorTool("ffmpeg", true, false, null, "ok", "7.0", 0, null)));
        Assert.Equal(ToolCheckResultKind.Found, foundByEngine.First(r => r.Name == "ffmpeg").ResultKind);

        var missingForEngine = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true, isFFmpegPresent: true, isBridgeOn: true,
            lastDoctorResult: DoctorResultWith(new EngineDoctorTool("ffmpeg", true, false, null, "missing", null, null, null)));
        var ffmpeg = missingForEngine.First(r => r.Name == "ffmpeg");
        Assert.Equal(ToolCheckResultKind.MissingRequired, ffmpeg.ResultKind);
        Assert.True(ffmpeg.IsAlarm);
    }

    [Fact]
    public void BuildRows_OptionalToolFoundInToolCheck_SaysFound()
    {
        var rows = SetupCheckRowBuilder.BuildRows(
            isEnginePresent: true, isFFmpegPresent: true, isBridgeOn: true,
            lastDoctorResult: DoctorResultWith(new EngineDoctorTool("mkvmerge", false, false, null, "ok", "80.0", 0, null)));

        Assert.Equal(ToolCheckResultKind.Found, rows.First(r => r.Name == "mkvmerge").ResultKind);
        Assert.Equal(ToolCheckResultKind.NotChecked, rows.First(r => r.Name == "mp4decrypt").ResultKind);
    }

    // The line must not promise what the app does not do. Today only the link box on New download
    // takes a dropped file, so every file type the text names must be one that box accepts.
    [Theory]
    [InlineData("en-US", true)]
    [InlineData("en-US", false)]
    [InlineData("zh-CN", true)]
    [InlineData("zh-CN", false)]
    [InlineData("zh-TW", true)]
    [InlineData("zh-TW", false)]
    [InlineData("en-US", true, false)]
    [InlineData("zh-CN", true, false)]
    [InlineData("zh-TW", true, false)]
    public void FormatDropAndBridgeHelp_NamesOnlyFileTypesTheLinkBoxAccepts_AndNoShortcuts(string culture, bool isBridgeOn, bool hasEngine = true)
    {
        var previous = LanguageService.Default.CurrentLanguage;
        var dir = Directory.CreateTempSubdirectory("drop-help-test");
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var text = SetupCheckRowBuilder.FormatDropAndBridgeHelp(isBridgeOn, hasEngine);

            var extensions = System.Text.RegularExpressions.Regex.Matches(text, @"\.[A-Za-z0-9]+(?=[\s,、)）.]|$)")
                .Select(m => m.Value).Where(v => v.Length > 2).Distinct().ToList();
            Assert.Contains(".m3u8", extensions);
            Assert.Contains(".har", extensions);
            Assert.Contains(".ism", extensions);

            foreach (var extension in extensions)
            {
                var file = Path.Combine(dir.FullName, "sample" + extension);
                File.WriteAllText(file, "x");
                Assert.True(
                    DropRouter.Classify(file) != DropDestination.Ignored,
                    $"The help text names {extension}, which the drop router does not accept ({culture}).");
            }

            foreach (var banned in new[] { "Ctrl+", "Alt+", "F5", "Cmd+", "Shift+" })
            {
                Assert.DoesNotContain(banned, text, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            LanguageService.Default.SetLanguage(previous);
            dir.Delete(recursive: true);
        }
    }

    // With no engine, New download is disabled, so the line must not start by sending the reader there.
    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    [InlineData("zh-TW")]
    public void FormatDropAndBridgeHelp_WithoutTheEngine_SaysToSetItUpFirst(string culture)
    {
        var previous = LanguageService.Default.CurrentLanguage;
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var ready = SetupCheckRowBuilder.FormatDropAndBridgeHelp(isBridgeOn: true);
            var missing = SetupCheckRowBuilder.FormatDropAndBridgeHelp(isBridgeOn: true, hasEngine: false);

            Assert.DoesNotContain("N_m3u8DL-RE", ready);
            Assert.True(missing.IndexOf("N_m3u8DL-RE", StringComparison.Ordinal) is >= 0 and < 12,
                $"The engine should come first: '{missing}'");
        }
        finally
        {
            LanguageService.Default.SetLanguage(previous);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FormatDropAndBridgeHelp_MentionsTheBrowserExtensionOnlyWhenTheBridgeIsOn(bool isBridgeOn)
    {
        var text = SetupCheckRowBuilder.FormatDropAndBridgeHelp(isBridgeOn);

        if (isBridgeOn)
        {
            Assert.Contains("browser", text, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.DoesNotContain("browser", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
