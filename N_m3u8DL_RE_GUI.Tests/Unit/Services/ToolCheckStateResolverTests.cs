#nullable enable
using System;
using System.Collections.Generic;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

[Collection("LocalizationSharedState")]
public class ToolCheckStateResolverTests
{
    private static EngineDoctorReport CreateReport(params EngineDoctorTool[] tools)
    {
        return new EngineDoctorReport(
            Application: "N_m3u8DL-RE 0.6.0",
            Os: "Windows",
            OsArchitecture: "x64",
            ProcessArchitecture: "x64",
            Runtime: ".NET 9.0.4",
            DynamicCodeSupported: true,
            Culture: "en-US",
            UiLanguage: "en-US",
            Executable: @"D:\Apps\N_m3u8DL-RE.exe",
            WorkingDirectory: @"D:\Apps",
            ConfigurationPath: null,
            ConfigurationEnabled: false,
            ConfigurationExists: false,
            Tools: tools
        );
    }

    [Fact]
    public void Resolve_SuccessWithMissingRequiredTool_ShowsBannerWithToolNameAndConsequence()
    {
        var ffmpeg = new EngineDoctorTool("ffmpeg", Required: true, Configured: false, Path: null, Status: "missing", Version: null, ExitCode: null, Detail: null);
        var report = CreateReport(ffmpeg);
        var result = new EngineDoctorResult(EngineDoctorStatus.Success, report);

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.MissingRequiredTool, state.StateKind);
        Assert.True(state.HasTable);
        Assert.True(state.HasBanner);
        Assert.Equal("ffmpeg", state.MissingToolName);
        Assert.Equal("ffmpeg is required and was not found", state.BannerTitle);
        Assert.Equal("Without it, downloads cannot be merged into a video file.", state.BannerBody);
        Assert.Equal("Set ffmpeg path", state.BannerActionText);
        Assert.False(state.CanRetry);
        Assert.False(state.CanGetEngine);
    }

    [Fact]
    public void Resolve_SuccessWithOnlyOptionalToolMissing_ShowsTableWithoutBanner()
    {
        var ffmpeg = new EngineDoctorTool("ffmpeg", Required: true, Configured: false, Path: @"C:\Tools\ffmpeg.exe", Status: "ok", Version: "7.1", ExitCode: 0, Detail: null);
        var mkvmerge = new EngineDoctorTool("mkvmerge", Required: false, Configured: false, Path: null, Status: "missing", Version: null, ExitCode: null, Detail: null);
        var report = CreateReport(ffmpeg, mkvmerge);
        var result = new EngineDoctorResult(EngineDoctorStatus.Success, report);

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.Success, state.StateKind);
        Assert.True(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Null(state.MissingToolName);
        Assert.Null(state.BannerTitle);
        Assert.Null(state.BannerBody);
        Assert.Null(state.BannerActionText);
    }

    [Fact]
    public void Resolve_SuccessWithErrorStatusTool_ShowsTableWithoutBanner()
    {
        var ffmpeg = new EngineDoctorTool("ffmpeg", Required: true, Configured: false, Path: @"C:\Tools\ffmpeg.exe", Status: "ok", Version: "7.1", ExitCode: 0, Detail: null);
        var mkvmerge = new EngineDoctorTool("mkvmerge", Required: false, Configured: false, Path: @"C:\Tools\mkvmerge.exe", Status: "error", Version: null, ExitCode: 1, Detail: null);
        var report = CreateReport(ffmpeg, mkvmerge);
        var result = new EngineDoctorResult(EngineDoctorStatus.Success, report);

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.Success, state.StateKind);
        Assert.True(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Null(state.MissingToolName);
    }

    [Fact]
    public void Resolve_SuccessWithRequiredToolInErrorStatus_DoesNotShowBanner()
    {
        // The banner shows only for a missing Required tool, never for an error status
        var ffmpeg = new EngineDoctorTool("ffmpeg", Required: true, Configured: false, Path: @"C:\Tools\ffmpeg.exe", Status: "error", Version: null, ExitCode: 1, Detail: "Probe crashed");
        var report = CreateReport(ffmpeg);
        var result = new EngineDoctorResult(EngineDoctorStatus.Success, report);

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.Success, state.StateKind);
        Assert.True(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Null(state.MissingToolName);
    }

    [Fact]
    public void Resolve_MissingRequiredToolOtherThanFfmpeg_ShowsBannerWithoutAnAction()
    {
        // Only ffmpeg has a path field to jump to; an action for any other tool would focus the wrong field.
        var tool = new EngineDoctorTool("mp4decrypt", Required: true, Configured: false, Path: null, Status: "missing", Version: null, ExitCode: null, Detail: null);
        var result = new EngineDoctorResult(EngineDoctorStatus.Success, CreateReport(tool));

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.True(state.HasBanner);
        Assert.Equal("mp4decrypt is required and was not found", state.BannerTitle);
        Assert.Null(state.BannerActionText);
    }

    [Fact]
    public void Resolve_SuccessWithoutAReport_FallsBackToTheEngineTooOldMessage()
    {
        var state = ToolCheckStateResolver.Resolve(new EngineDoctorResult(EngineDoctorStatus.Success, null));

        Assert.False(state.HasTable);
        Assert.True(state.CanGetEngine);
        Assert.Equal("Tool check needs a newer engine", state.Title);
    }

    [Fact]
    public void Resolve_Unsupported_ShowsEngineTooOldState()
    {
        var result = new EngineDoctorResult(EngineDoctorStatus.Unsupported, null, "Doctor unavailable");

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.Unsupported, state.StateKind);
        Assert.False(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Equal("Tool check needs a newer engine", state.Title);
        Assert.Equal("N_m3u8DL-RE did not send a tool report. This usually means the engine is older than 0.6.0.", state.Lead);
        Assert.True(state.CanGetEngine);
        Assert.False(state.CanRetry);
    }

    [Fact]
    public void Resolve_Timeout_WithShortInjectedTimeout_ShowsInjectedSecondsWithoutWaiting()
    {
        var result = new EngineDoctorResult(EngineDoctorStatus.Timeout, null, "Timed out");

        var state = ToolCheckStateResolver.Resolve(result, timeout: TimeSpan.FromSeconds(5));

        Assert.Equal(ToolCheckStateKind.Timeout, state.StateKind);
        Assert.False(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Equal("Tool check timed out", state.Title);
        Assert.Contains("5 seconds", state.Lead);
        Assert.True(state.CanRetry);
        Assert.False(state.CanGetEngine);
    }

    [Fact]
    public void Resolve_Timeout_WithDefaultTimeout_ReadsFromEngineDoctorServiceDefaultTimeout()
    {
        var result = new EngineDoctorResult(EngineDoctorStatus.Timeout, null, "Timed out");

        var state = ToolCheckStateResolver.Resolve(result);

        var expectedSeconds = (int)EngineDoctorService.DefaultTimeout.TotalSeconds;
        Assert.Contains($"{expectedSeconds} seconds", state.Lead);
        Assert.True(state.CanRetry);
    }

    [Fact]
    public void Resolve_Failed_ShowsTheRealErrorAndOffersARetry()
    {
        var result = new EngineDoctorResult(EngineDoctorStatus.Failed, null, "Unexpected engine crash");

        var state = ToolCheckStateResolver.Resolve(result);

        Assert.Equal(ToolCheckStateKind.Failed, state.StateKind);
        Assert.False(state.HasTable);
        Assert.False(state.HasBanner);
        Assert.Equal("Tool check failed", state.Title);
        // The engine did not run at all, so its age is not the problem.
        Assert.Equal("Unexpected engine crash", state.Lead);
        Assert.False(state.CanGetEngine);
        Assert.True(state.CanRetry);
    }

    [Fact]
    public void Resolve_AsksTheLocalizerForTheDocumentedKeys()
    {
        Func<string, string, string> echo = (key, _) => key;

        var missingRequired = new EngineDoctorResult(EngineDoctorStatus.Success, CreateReport(
            new EngineDoctorTool("ffmpeg", true, false, null, "missing", null, null, null)));
        var stateMissing = ToolCheckStateResolver.Resolve(missingRequired, localizer: echo);
        Assert.Equal("Str_DoctorWindowTitle", stateMissing.Title);
        Assert.Equal("Str_DoctorLead", stateMissing.Lead);
        Assert.Equal("Str_DoctorBannerMissingTitle", stateMissing.BannerTitle);
        Assert.Equal("Str_DoctorBannerFfmpegBody", stateMissing.BannerBody);
        Assert.Equal("Str_DoctorBannerFfmpegAction", stateMissing.BannerActionText);

        var unsupported = new EngineDoctorResult(EngineDoctorStatus.Unsupported);
        var stateUnsupported = ToolCheckStateResolver.Resolve(unsupported, localizer: echo);
        Assert.Equal("Str_DoctorUnsupportedTitle", stateUnsupported.Title);
        Assert.Equal("Str_DoctorUnsupportedMsg", stateUnsupported.Lead);

        var timeout = new EngineDoctorResult(EngineDoctorStatus.Timeout);
        var stateTimeout = ToolCheckStateResolver.Resolve(timeout, timeout: TimeSpan.FromSeconds(10), localizer: echo);
        Assert.Equal("Str_DoctorTimeoutTitle", stateTimeout.Title);
        Assert.Equal("Str_DoctorTimeoutMsg", stateTimeout.Lead);
    }
}
