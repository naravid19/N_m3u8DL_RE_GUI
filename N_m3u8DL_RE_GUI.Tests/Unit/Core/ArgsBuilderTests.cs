#nullable enable
using N_m3u8DL_RE_GUI.Core;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Core;

/// <summary>
/// Unit tests for ArgsBuilder.
/// </summary>
public class ArgsBuilderTests
{
    private static int NonDefaultThreadCount => Environment.ProcessorCount == 1 ? 2 : 1;

    [Fact]
    public void Build_WithBasicOptions_ShouldGenerateCorrectArguments()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SaveDir = "C:\\Downloads",
            SaveName = "MyVideo",
            ThreadCount = NonDefaultThreadCount
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("\"https://example.com/video.m3u8\"", result);
        Assert.Contains("--save-dir \"C:\\Downloads\"", result);
        Assert.Contains("--save-name \"MyVideo\"", result);
        Assert.Contains($"--thread-count {NonDefaultThreadCount}", result);
    }

    [Fact]
    public void Build_WithCookiesFileAndLiveIdleTimeout_ShouldIncludeFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            CookiesFile = @"C:\a b\c.txt",
            LiveIdleTimeout = 30
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--cookies \"C:\\a b\\c.txt\"", result);
        Assert.Contains("--live-idle-timeout 30", result);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", 0)]
    [InlineData("   ", -1)]
    public void Build_WithEmptyOrZeroCookiesAndIdleTimeout_ShouldOmitFlags(string? cookiesFile, int? idleTimeout)
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            CookiesFile = cookiesFile,
            LiveIdleTimeout = idleTimeout
        };

        var result = ArgsBuilder.Build(options);

        Assert.DoesNotContain("--cookies", result);
        Assert.DoesNotContain("--live-idle-timeout", result);
    }

    [Fact]
    public void Build_WithVodDropPartsInterfaceAndLiveCatchup_ShouldIncludeFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            VodDropParts = "0,2-4",
            NetworkInterface = "eth1",
            LiveCatchup = "01:00:00"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--vod-drop-parts \"0,2-4\"", result);
        Assert.Contains("--interface \"eth1\"", result);
        Assert.Contains("--live-catchup \"01:00:00\"", result);
    }

    [Fact]
    public void Build_WithInterfaceContainingSpaces_ShouldQuoteValue()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            NetworkInterface = "Ethernet 2"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--interface \"Ethernet 2\"", result);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "", "")]
    [InlineData("   ", "   ", "   ")]
    public void Build_WithEmptyPlan3Options_ShouldOmitFlags(string? vodParts, string? iface, string? catchup)
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            VodDropParts = vodParts,
            NetworkInterface = iface,
            LiveCatchup = catchup
        };

        var result = ArgsBuilder.Build(options);

        Assert.DoesNotContain("--vod-drop-parts", result);
        Assert.DoesNotContain("--interface", result);
        Assert.DoesNotContain("--live-catchup", result);
    }

    [Fact]
    public void Build_WithMultipleHeaders_ShouldGenerateMultipleHFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            Headers = "Cookie: session=123|User-Agent: Mozilla/5.0|Origin: https://example.com"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("-H \"Cookie: session=123\"", result);
        Assert.Contains("-H \"User-Agent: Mozilla/5.0\"", result);
        Assert.Contains("-H \"Origin: https://example.com\"", result);
    }

    [Fact]
    public void Build_WithMultipleKeys_ShouldGenerateMultipleKeyFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            Key = "key1:val1|key2:val2"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--key \"key1:val1\"", result);
        Assert.Contains("--key \"key2:val2\"", result);
    }

    [Fact]
    public void Build_WithDecryptionOptions_ShouldIncludeDecryptionFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            DecryptionEngine = "SHAKA_PACKAGER",
            DecryptionBinaryPath = @"C:\Tools\shaka.exe",
            MP4RealTimeDecryption = true,
            CustomHLSMethod = "AES_128",
            CustomHLSKey = "my-key",
            CustomHLSIv = "my-iv",
            KeyTextFile = @"C:\keys\keys.txt"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--decryption-engine SHAKA_PACKAGER", result);
        Assert.Contains("--decryption-binary-path \"C:\\Tools\\shaka.exe\"", result);
        Assert.Contains("--mp4-real-time-decryption", result);
        Assert.Contains("--custom-hls-method \"AES_128\"", result);
        Assert.Contains("--custom-hls-key \"my-key\"", result);
        Assert.Contains("--custom-hls-iv \"my-iv\"", result);
        Assert.Contains("--key-text-file \"C:\\keys\\keys.txt\"", result);
    }

    [Fact]
    public void Build_WhenCustomHlsMethodAndUiLanguageAreNull_ShouldOmitFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            CustomHLSMethod = null,
            UILanguage = null
        };

        var result = ArgsBuilder.Build(options);

        Assert.DoesNotContain("--custom-hls-method", result);
        Assert.DoesNotContain("--ui-language", result);
    }

    [Fact]
    public void Build_WithBooleanOptions_ShouldIncludeEnabledFlags()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            DelAfterDone = true,
            SelectAudio = "best",
            DropVideo = "true",
            SkipMerge = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--del-after-done", result);
        Assert.Contains("--select-audio \"best\"", result);
        Assert.Contains("--drop-video \"true\"", result);
        Assert.Contains("--skip-merge", result);
    }

    [Fact]
    public void Build_WithTimeRange_ShouldIncludeRangeParameter()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            RangeStart = "00:05:00",
            RangeEnd = "00:10:00"
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--custom-range \"00:05:00-00:10:00\"", result);
    }

    [Fact]
    public void Build_WithDefaultTimeRange_ShouldNotIncludeRangeParameter()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            RangeStart = "00:00:00",
            RangeEnd = "00:00:00"
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.DoesNotContain("--custom-range", result);
    }

    [Fact]
    public void Build_WithSubtitleOptions_ShouldIncludeSubtitleParameters()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SubOnly = true,
            SubFormat = "VTT",
            AutoSubtitleFix = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--sub-only", result);
        Assert.Contains("--sub-format VTT", result);
        Assert.Contains("--auto-subtitle-fix", result);
    }

    [Fact]
    public void Build_WithEmptyInput_ShouldReturnDefaultSettings()
    {
        // Arrange
        var options = new DownloadOptions
        {
            ThreadCount = NonDefaultThreadCount,
            DownloadRetryCount = 5,
            HttpRequestTimeout = 200
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains($"--thread-count {NonDefaultThreadCount}", result);
        Assert.Contains("--download-retry-count 5", result);
        Assert.Contains("--http-request-timeout 200", result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(7)]
    public void Build_AlwaysSendsTheRetryCount(int retries)
    {
        // The engine's own default moved from 3 to 7, so a count left out is not the one on screen.
        var result = ArgsBuilder.Build(new DownloadOptions { DownloadRetryCount = retries });

        Assert.Contains($"--download-retry-count {retries}", result);
    }

    [Fact]
    public void Build_WithNullInput_ShouldHandleGracefully()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = null,
            ThreadCount = NonDefaultThreadCount
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains($"--thread-count {NonDefaultThreadCount}", result);
    }

    [Fact]
    public void Build_WithSubOnlyAndSubFormat_ShouldIncludeBoth()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SubOnly = true,
            SubFormat = "VTT"
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--sub-only", result);
        Assert.Contains("--sub-format VTT", result);
    }

    // Checked with engine 0.6.0: it writes .srt only with its subtitle fix on, and takes SRT when no
    // format is given. So each row is what the engine needs to save the picked format.
    [Theory]
    [InlineData("SRT", false, false, " --sub-format SRT --auto-subtitle-fix ")]
    [InlineData("SRT", false, true, " --sub-format SRT --auto-subtitle-fix ")]
    [InlineData("srt", false, false, " --sub-format SRT --auto-subtitle-fix ")]
    [InlineData("VTT", true, false, " --sub-format VTT --auto-subtitle-fix ")]
    [InlineData("VTT", false, false, " --sub-format VTT --auto-subtitle-fix false ")]
    public void Build_SendsWhatThePickedSubtitleFormatNeeds(string format, bool fixTiming, bool subOnly, string expected)
    {
        var result = ArgsBuilder.Build(new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SubFormat = format,
            AutoSubtitleFix = fixTiming,
            SubOnly = subOnly
        });

        Assert.Contains(expected, result + " ");
        Assert.Equal(expected.EndsWith("false "), (result + " ").Contains("--auto-subtitle-fix false "));
    }

    [Fact]
    public void Build_WithAllBooleanFlags_ShouldIncludeAllFlags()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            DelAfterDone = true,
            NoDateInfo = true,
            UseSystemProxy = false,
            SkipDownload = true,
            SkipMerge = true,
            BinaryMerge = true,
            SelectAudio = "best",
            DropVideo = "true",
            CheckSegmentsCount = false,
            ConcurrentDownload = true,
            SubOnly = true,
            AutoSubtitleFix = true,
            AutoSelect = true,
            UseFFmpegConcatDemuxer = true,
            AllowHlsMultiExtMap = true,
            NoLog = true,
            AppendUrlParams = true,
            DisableUpdateCheck = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--del-after-done", result);
        Assert.Contains("--no-date-info", result);
        Assert.Contains("--use-system-proxy false", result);
        Assert.Contains("--skip-download", result);
        Assert.Contains("--skip-merge", result);
        Assert.Contains("--binary-merge", result);
        Assert.Contains("--select-audio \"best\"", result);
        Assert.Contains("--check-segments-count false", result);
        Assert.Contains("--concurrent-download", result);
        Assert.Contains("--sub-only", result);
        Assert.Contains("--auto-subtitle-fix", result);
        Assert.Contains("--auto-select", result);
        Assert.Contains("--use-ffmpeg-concat-demuxer", result);
        Assert.Contains("--allow-hls-multi-ext-map", result);
        Assert.Contains("--no-log", result);
        Assert.Contains("--append-url-params", result);
        Assert.Contains("--disable-update-check", result);
    }

    [Fact]
    public void Build_WithLiveStreamingOptions_ShouldIncludeLiveFlags()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/live.m3u8",
            LivePerformAsVod = true,
            LiveRealTimeMerge = true,
            LiveKeepSegments = false,
            LivePipeMux = true,
            LiveFixVttByAudio = true,
            LiveRecordLimit = "01:00:00",
            LiveWaitTime = 15,
            LiveTakeCount = 32
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--live-perform-as-vod", result);
        Assert.Contains("--live-real-time-merge", result);
        Assert.Contains("--live-keep-segments false", result);
        Assert.Contains("--live-pipe-mux", result);
        Assert.Contains("--live-fix-vtt-by-audio", result);
        Assert.Contains("--live-record-limit \"01:00:00\"", result);
        Assert.Contains("--live-wait-time 15", result);
        Assert.Contains("--live-take-count 32", result);
    }

    [Fact]
    public void Build_WithMuxOptions_ShouldIncludeMuxFlags()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MuxAfterDone = true,
            MuxFormat = "mp4",
            Muxer = "ffmpeg",
            MuxKeepFiles = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--mux-after-done format=mp4:muxer=ffmpeg:keep=true", result);
    }

    // The engine puts whatever it saved into the video container, so a subtitle came out as an
    // .mp4 without a picture (engine 0.6.0). One kind of track has nothing to be joined with.
    [Theory]
    [InlineData(true, null, null, false)]
    [InlineData(false, ".*", null, false)]
    [InlineData(false, "all", null, false)]
    [InlineData(false, "res=720", null, true)]
    [InlineData(false, ".*", "path=C:/sub.srt", true)]
    public void Build_JoinsOnlyWhenThereIsSomethingToJoin(bool subOnly, string? dropVideo, string? import, bool joins)
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MuxAfterDone = true,
            MuxFormat = "mp4",
            SubOnly = subOnly,
            DropVideo = dropVideo,
            MuxImport = import
        };

        Assert.Equal(joins, ArgsBuilder.Build(options).Contains("--mux-after-done"));
    }

    [Fact]
    public void Build_WithMuxSkipSubtitle_ShouldIncludeSkipSubInMuxFlags()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MuxAfterDone = true,
            MuxFormat = "mkv",
            Muxer = "mkvmerge",
            MuxSkipSubtitle = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--mux-after-done format=mkv:muxer=mkvmerge:skip_sub=true", result);
    }

    [Fact]
    public void Build_WithMuxImport_ShouldIncludeMuxImportFlag()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MuxImport = @"C:\subs\episode01.srt"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--mux-import \"C:\\subs\\episode01.srt\"", result);
    }

    [Fact]
    public void Build_WithMaxSpeed_ShouldIncludeSpeedLimit()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MaxSpeed = "15M"
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--max-speed 15M", result);
    }

    [Fact]
    public void Build_WithParityOptions_ShouldIncludeNewArguments()
    {
        // Arrange
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            TmpDir = "C:\\Temp\\Segments",
            CustomHLSKey = "ABCD1234",
            UrlProcessorArgs = "--token abc",
            TaskStartAt = "20260301101530",
            ForceAnsiConsole = true,
            NoAnsiColor = true
        };

        // Act
        var result = ArgsBuilder.Build(options);

        // Assert
        Assert.Contains("--tmp-dir \"C:\\Temp\\Segments\"", result);
        Assert.Contains("--custom-hls-key \"ABCD1234\"", result);
        Assert.Contains("--urlprocessor-args \"--token abc\"", result);
        Assert.Contains("--task-start-at \"20260301101530\"", result);
        Assert.Contains("--force-ansi-console", result);
        Assert.Contains("--no-ansi-color", result);
    }

    [Fact]
    public void NormalizeSaveDir_ShouldPreserveDriveRoot()
    {
        Assert.Equal("C:\\", OptionValueNormalizer.NormalizeSaveDir("C:\\"));
    }

    [Fact]
    public void NormalizeSaveDir_ShouldTrimTrailingSeparatorsForNormalPath()
    {
        Assert.Equal("C:\\Downloads", OptionValueNormalizer.NormalizeSaveDir("C:\\Downloads\\"));
    }

    [Fact]
    public void Build_WithRootSaveDir_ShouldEscapeTrailingBackslashInQuotedArgument()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SaveDir = @"C:\"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--save-dir \"C:\\\\\"", result);
    }

    [Fact]
    public void Build_WithQuotedValue_ShouldEscapeInnerDoubleQuotes()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            SaveName = "My \"Video\""
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--save-name \"My \\\"Video\\\"\"", result);
    }

    [Fact]
    public void Build_WithLogFilePath_ShouldIncludeLogFilePathArgument()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            LogFilePath = @"C:\Logs\download.log"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--log-file-path", result);
        Assert.Contains(@"C:\Logs\download.log", result);
    }

    [Fact]
    public void Build_WithEmptyLogFilePath_ShouldNotIncludeLogFilePathArgument()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            LogFilePath = ""
        };

        var result = ArgsBuilder.Build(options);

        Assert.DoesNotContain("--log-file-path", result);
    }

    [Fact]
    public void Build_WithMkvmergeBinaryPath_ShouldIncludeMkvmergeBinaryPathArgument()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/video.m3u8",
            MkvmergeBinaryPath = @"C:\Tools\mkvmerge.exe"
        };

        var result = ArgsBuilder.Build(options);

        Assert.Contains("--mkvmerge-binary-path", result);
        Assert.Contains(@"C:\Tools\mkvmerge.exe", result);
    }

    [Fact]
    public void Build_HeadersSeparatedByNewline_ProducesOneFlagEach()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/a.m3u8",
            Headers = "Referer: https://example.com/\nUser-Agent: Mozilla/5.0"
        };

        var args = ArgsBuilder.Build(options);

        Assert.Contains("-H \"Referer: https://example.com/\"", args);
        Assert.Contains("-H \"User-Agent: Mozilla/5.0\"", args);
    }

    [Fact]
    public void Build_CfRefererWithoutRefererHeader_PassesItToTheEngine()
    {
        // The browser-capture flow puts the player page in CfReferer; the engine needs
        // the same Referer or a Referer-checking CDN answers its segment requests with 403.
        var options = new DownloadOptions
        {
            Input = "https://cdn.example.com/a.m3u8",
            Headers = "Cookie: a=b",
            CfReferer = "https://site.example.com/ep/1/"
        };

        var args = ArgsBuilder.Build(options);

        Assert.Contains("-H \"Referer: https://site.example.com/ep/1/\"", args);
        Assert.Contains("-H \"Cookie: a=b\"", args);
    }

    [Theory]
    [InlineData("referer: https://other.example.com/")]
    [InlineData("Referer: https://other.example.com/\nCookie: a=b")]
    public void Build_ExplicitRefererHeader_WinsOverCfReferer(string headers)
    {
        var options = new DownloadOptions
        {
            Input = "https://cdn.example.com/a.m3u8",
            Headers = headers,
            CfReferer = "https://site.example.com/ep/1/"
        };

        var args = ArgsBuilder.Build(options);

        Assert.DoesNotContain("site.example.com", args);
    }

    [Fact]
    public void Build_RefererRuleForInputHost_PassesItToTheEngine()
    {
        var rules = new Dictionary<string, string> { ["cdn.example.com"] = "https://site.example.com/" };
        var options = new DownloadOptions { Input = "https://v1.cdn.example.com/a.m3u8" };

        Assert.Contains("-H \"Referer: https://site.example.com/\"", ArgsBuilder.Build(options, rules));
        Assert.DoesNotContain("Referer", ArgsBuilder.Build(new DownloadOptions { Input = "https://other.example.org/a.m3u8" }, rules));
    }

    [Fact]
    public void Build_BlankCfReferer_AddsNoRefererHeader()
    {
        var options = new DownloadOptions
        {
            Input = "https://cdn.example.com/a.m3u8",
            CfReferer = "  "
        };

        Assert.DoesNotContain("Referer", ArgsBuilder.Build(options));
    }

    [Fact]
    public void Build_HeadersSeparatedByPipe_StillWorkForExistingConfigs()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/a.m3u8",
            Headers = "Referer: https://example.com/|User-Agent: Mozilla/5.0"
        };

        var args = ArgsBuilder.Build(options);

        Assert.Contains("-H \"Referer: https://example.com/\"", args);
        Assert.Contains("-H \"User-Agent: Mozilla/5.0\"", args);
    }

    [Fact]
    public void Build_CrLfSeparatedHeaders_DoNotProduceEmptyFlags()
    {
        var options = new DownloadOptions
        {
            Input = "https://example.com/a.m3u8",
            Headers = "Referer: https://example.com/\r\nUser-Agent: Mozilla/5.0"
        };

        var args = ArgsBuilder.Build(options);

        Assert.DoesNotContain("-H \"\"", args);
        Assert.Equal(2, args.Split("-H ").Length - 1);
    }

    // The engine runs without a window, so nobody can answer its stream picker: with nothing
    // selected it waits forever on any stream that has more than one track.
    [Fact]
    public void Build_WithNoTrackChoice_PicksTheBestInsteadOfWaitingForInput()
    {
        Assert.Contains(" --auto-select", ArgsBuilder.Build(new DownloadOptions { Input = "https://cdn.example.com/master.m3u8" }));
        // Dropping tracks selects none, so the engine would still ask.
        Assert.Contains(" --auto-select", ArgsBuilder.Build(new DownloadOptions { Input = "https://cdn.example.com/master.m3u8", DropSubtitle = "lang=en" }));
    }

    [Fact]
    public void Build_WithATrackChoice_DoesNotOverrideItWithAutoSelect()
    {
        // --auto-select wins over every --select-*, so adding it would ignore the user's choice.
        foreach (var options in new[]
                 {
                     new DownloadOptions { SelectVideo = "res=1080*" },
                     new DownloadOptions { SelectAudio = "best" },
                     new DownloadOptions { SelectSubtitle = "all" },
                     new DownloadOptions { SubOnly = true },
                 })
        {
            options.Input = "https://cdn.example.com/master.m3u8";
            Assert.DoesNotContain("--auto-select", ArgsBuilder.Build(options));
        }
    }
}
