#nullable enable
using System.Text;
using N_m3u8DL_RE_GUI.Core.Capture;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// Build command-line arguments for N_m3u8DL-RE.
/// </summary>
public static class ArgsBuilder
{
    /// <summary>
    /// Build command-line arguments from download options.
    /// </summary>
    /// <param name="options">Download configuration options</param>
    /// <param name="refererRules">Host-to-Referer rules; null reads the machine's referer-rules.json</param>
    /// <returns>Formatted command-line arguments string</returns>
    public static string Build(DownloadOptions options, IReadOnlyDictionary<string, string>? refererRules = null)
    {
        var sb = new StringBuilder();
        
        // ============================================
        // Input URL (required)
        // ============================================
        sb.AppendQuoted(options.Input);
        
        // ============================================
        // Basic Settings
        // ============================================
        sb.AppendIfNotEmpty("--tmp-dir", options.TmpDir);
        sb.AppendIfNotEmpty("--save-dir", options.SaveDir);
        sb.AppendIfNotEmpty("--save-name", options.SaveName);
        sb.AppendIfNotEmpty("--save-pattern", options.SavePattern);
        sb.AppendIfNotEmpty("--log-file-path", options.LogFilePath);
        sb.AppendIfNotEmpty("--base-url", options.BaseUrl);
        
        // Headers - RE supports multiple -H "key: value"
        if (!string.IsNullOrWhiteSpace(options.Headers))
        {
            var headers = HeaderParser.SplitHeaderLines(options.Headers);
            foreach (var header in headers)
            {
                if (!string.IsNullOrWhiteSpace(header))
                {
                    sb.Append(" -H").AppendQuoted(header.Trim());
                }
            }
        }
        
        // The Cloudflare fallback already sends this Referer; the engine needs it too, or a
        // Referer-checking CDN answers its segment requests with 403 and the fallback starts.
        var referer = ResolveEngineReferer(options, refererRules);
        if (referer != null)
            sb.Append(" -H").AppendQuoted($"Referer: {referer}");

        // ============================================
        // Thread & Performance Settings
        // ============================================
        // Only emit if different from N_m3u8DL-RE defaults
        if (options.ThreadCount > 0 && options.ThreadCount != Environment.ProcessorCount)
            sb.Append($" --thread-count {options.ThreadCount}");
        
        // Always written out: the engine's default changed from 3 to 7, and 0 means no retry.
        if (options.DownloadRetryCount >= 0)
            sb.Append($" --download-retry-count {options.DownloadRetryCount}");
        
        if (options.HttpRequestTimeout > 0 && options.HttpRequestTimeout != 100)
            sb.Append($" --http-request-timeout {options.HttpRequestTimeout}");
        
        // Max Speed - format like "15M" or "100K"
        if (!string.IsNullOrWhiteSpace(options.MaxSpeed) && options.MaxSpeed != "0")
            sb.Append($" --max-speed {options.MaxSpeed}");
        
        // ============================================
        // Network Settings
        // ============================================
        sb.AppendIfNotEmpty("--custom-proxy", options.Proxy);
        
        if (!options.UseSystemProxy)
            sb.Append(" --use-system-proxy false");

        sb.AppendIfNotEmpty("--interface", options.NetworkInterface);
        
        // ============================================
        // Time Range Settings
        // ============================================
        if (options.HasTimeRange)
        {
            sb.Append(" --custom-range").AppendQuoted($"{options.RangeStart}-{options.RangeEnd}");
        }
        
        // ============================================
        // Encryption Settings
        // ============================================
        if (!string.IsNullOrWhiteSpace(options.Key))
        {
            // Support multiple keys separated by |
            var keys = options.Key.Split('|');
            foreach (var key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    sb.Append(" --key").AppendQuoted(key.Trim());
                }
            }
        }
        
        sb.AppendIfNotEmpty("--key-text-file", options.KeyTextFile);
        sb.AppendIfNotEmpty("--custom-hls-method", options.CustomHLSMethod);
        sb.AppendIfNotEmpty("--custom-hls-key", options.CustomHLSKey);
        sb.AppendIfNotEmpty("--custom-hls-iv", options.CustomHLSIv);
        
        if (options.DecryptionEngine != "MP4DECRYPT")
            sb.Append($" --decryption-engine {options.DecryptionEngine}");
        
        sb.AppendIfNotEmpty("--decryption-binary-path", options.DecryptionBinaryPath);
        sb.AppendIfTrue("--mp4-real-time-decryption", options.MP4RealTimeDecryption);
        
        // ============================================
        // Output & Merge Settings
        // ============================================
        sb.AppendIfTrue("--skip-merge", options.SkipMerge);
        sb.AppendIfTrue("--skip-download", options.SkipDownload);
        sb.AppendIfTrue("--binary-merge", options.BinaryMerge);
        sb.AppendIfTrue("--use-ffmpeg-concat-demuxer", options.UseFFmpegConcatDemuxer);
        // The CLI defaults --del-after-done to true, so an unchecked box must be sent as false.
        sb.Append(options.DelAfterDone ? " --del-after-done" : " --del-after-done false");
        sb.AppendIfTrue("--no-date-info", options.NoDateInfo);
        
        if (!options.WriteMetaJson)
            sb.Append(" --write-meta-json false");
        
        if (!options.CheckSegmentsCount)
            sb.Append(" --check-segments-count false");
        
        sb.AppendIfNotEmpty("--ffmpeg-binary-path", options.FFmpegBinaryPath);
        sb.AppendIfNotEmpty("--mkvmerge-binary-path", options.MkvmergeBinaryPath);
        
        // ============================================
        // Stream Selection Settings
        // ============================================
        // With no rule that selects a track, the engine asks in its console. The GUI starts it
        // without a window, so nobody can answer and the job hangs. Take the best tracks instead.
        // Not when there is a rule: --auto-select wins over every --select-*.
        var hasTrackChoice = options.SubOnly
            || !string.IsNullOrWhiteSpace(options.SelectVideo)
            || !string.IsNullOrWhiteSpace(options.SelectAudio)
            || !string.IsNullOrWhiteSpace(options.SelectSubtitle);
        sb.AppendIfTrue("--auto-select", options.AutoSelect || !hasTrackChoice);
        sb.AppendIfTrue("--concurrent-download", options.ConcurrentDownload);
        
        // Advanced stream selection
        sb.AppendIfNotEmpty("--select-video", options.SelectVideo);
        sb.AppendIfNotEmpty("--select-audio", options.SelectAudio);
        sb.AppendIfNotEmpty("--select-subtitle", options.SelectSubtitle);
        sb.AppendIfNotEmpty("--drop-video", options.DropVideo);
        sb.AppendIfNotEmpty("--drop-audio", options.DropAudio);
        sb.AppendIfNotEmpty("--drop-subtitle", options.DropSubtitle);
        
        // Note: AudioOnly checkbox is now mapped to SelectAudio + DropVideo
        // directly in BuildArgsRE(), so no legacy conversion needed here.
        
        // ============================================
        // Subtitle Settings
        // ============================================
        sb.AppendIfTrue("--sub-only", options.SubOnly);
        var subFormat = options.SubFormat?.Trim().ToUpperInvariant();
        sb.AppendIfTrue($"--sub-format {subFormat}", !string.IsNullOrEmpty(subFormat));
        
        // Same as --del-after-done: the CLI default is true. Without the fix the engine does not
        // convert, and saves a .vtt whatever the format says, so SRT always needs it.
        sb.Append(options.AutoSubtitleFix || subFormat == "SRT" ? " --auto-subtitle-fix" : " --auto-subtitle-fix false");
        
        // ============================================
        // Mux Settings
        // ============================================
        // Sound only or subtitles only: the engine would still wrap the one file in a video
        // container, so an .m4a or .srt would come out as an .mp4 without a picture.
        var nothingToJoin = (options.SubOnly || options.DropsAllVideo)
            && string.IsNullOrWhiteSpace(options.MuxImport);
        if (options.MuxAfterDone && !nothingToJoin && !string.IsNullOrWhiteSpace(options.MuxFormat))
        {
            var muxOptions = new StringBuilder();
            muxOptions.Append($"format={options.MuxFormat.ToLower()}");
            
            if (!string.IsNullOrWhiteSpace(options.Muxer))
                muxOptions.Append($":muxer={options.Muxer.ToLower()}");
            
            if (options.MuxKeepFiles)
                muxOptions.Append(":keep=true");

            if (options.MuxSkipSubtitle)
                muxOptions.Append(":skip_sub=true");

            if (!string.IsNullOrWhiteSpace(options.MuxBinPath))
            {
                // RE splits this option on ':', so a drive letter has to be escaped as "C\:"
                // (the form its own --morehelp prints) or the path arrives as bare "C" — and
                // it goes last because RE's unescaper drops every backslash collected so far
                // each time it meets an escaped colon, so a path ending in '\' must not be
                // followed by another ':key=value' pair.
                // The mux option is one unquoted token, so only the path is quoted: the
                // Windows parser keeps a quoted run inside the token it appears in.
                // ponytail: one escaped colon per value is all RE survives; a second one
                // (an alternate-data-stream path) would need the upstream parser fixed.
                muxOptions.Append(":bin_path=")
                    .Append(StringBuilderExtensions.QuoteForWindowsArgument(options.MuxBinPath.Replace(":", @"\:")));
            }

            sb.Append($" --mux-after-done {muxOptions}");
        }
        
        // Mux Import - external files
        if (!string.IsNullOrWhiteSpace(options.MuxImport))
        {
            sb.Append(" --mux-import").AppendQuoted(options.MuxImport);
        }
        
        // ============================================
        // Live Streaming Settings
        // ============================================
        sb.AppendIfTrue("--live-perform-as-vod", options.LivePerformAsVod);
        sb.AppendIfTrue("--live-real-time-merge", options.LiveRealTimeMerge);
        
        if (!options.LiveKeepSegments)
            sb.Append(" --live-keep-segments false");
        
        sb.AppendIfTrue("--live-pipe-mux", options.LivePipeMux);
        sb.AppendIfTrue("--live-fix-vtt-by-audio", options.LiveFixVttByAudio);
        sb.AppendIfNotEmpty("--live-record-limit", options.LiveRecordLimit);
        
        if (options.LiveWaitTime.HasValue)
            sb.Append($" --live-wait-time {options.LiveWaitTime.Value}");
        
        if (options.LiveTakeCount != 16) // Only add if not default
            sb.Append($" --live-take-count {options.LiveTakeCount}");
        
        if (options.LiveIdleTimeout.HasValue && options.LiveIdleTimeout.Value > 0)
            sb.Append($" --live-idle-timeout {options.LiveIdleTimeout.Value}");

        sb.AppendIfNotEmpty("--live-catchup", options.LiveCatchup);

        // ============================================
        // Advanced Settings
        // ============================================
        if (options.LogLevel != "INFO")
            sb.Append($" --log-level {options.LogLevel}");
        
        sb.AppendIfNotEmpty("--ui-language", options.UILanguage);
        sb.AppendIfNotEmpty("--urlprocessor-args", options.UrlProcessorArgs);
        sb.AppendIfNotEmpty("--ad-keyword", options.AdKeyword);
        sb.AppendIfNotEmpty("--vod-drop-parts", options.VodDropParts);
        sb.AppendIfNotEmpty("--cookies", options.CookiesFile);
        sb.AppendIfNotEmpty("--task-start-at", options.TaskStartAt);
        sb.AppendIfTrue("--append-url-params", options.AppendUrlParams);
        sb.AppendIfTrue("--no-log", options.NoLog);
        sb.AppendIfTrue("--allow-hls-multi-ext-map", options.AllowHlsMultiExtMap);
        sb.AppendIfTrue("--force-ansi-console", options.ForceAnsiConsole);
        sb.AppendIfTrue("--no-ansi-color", options.NoAnsiColor);
        sb.AppendIfTrue("--disable-update-check", options.DisableUpdateCheck);
        
        return sb.ToString().Trim();
    }

    /// <summary>
    /// The Referer to add for the engine: the CF Referer box, else the machine's
    /// referer-rules.json entry for the input host. An explicit Referer header always wins,
    /// and no origin guess is made (unlike the fallback) so ordinary downloads are unchanged.
    /// </summary>
    private static string? ResolveEngineReferer(DownloadOptions options, IReadOnlyDictionary<string, string>? rules)
    {
        if (HeaderParser.Parse(options.Headers).ContainsKey("Referer"))
            return null;

        var explicitReferer = options.CfReferer?.Trim();
        if (!string.IsNullOrEmpty(explicitReferer))
            return explicitReferer;

        if (Uri.TryCreate(options.Input?.Trim(), UriKind.Absolute, out var uri))
            return RefererRules.Find(rules ?? RefererRules.Load(), uri.Host);

        return null;
    }
}

/// <summary>
/// Extension methods for StringBuilder, and the Windows argument escaper they share
/// with CfCommandBuilder.
/// </summary>
public static class StringBuilderExtensions
{
    /// <summary>Cached so the fast path below really is allocation-free.</summary>
    private static readonly char[] EscapeChars = { '\\', '"' };

    /// <summary>
    /// The one Windows argument escaper: wraps <paramref name="value"/> in quotes so
    /// CommandLineToArgvW (and the CRT) reads it back as exactly one argument.
    /// </summary>
    internal static string QuoteForWindowsArgument(string value)
    {
        // Fast path: if no quotes or backslashes are present, wrapping in quotes is sufficient.
        if (value.IndexOfAny(EscapeChars) < 0)
        {
            return $"\"{value}\"";
        }

        // Follow CommandLineToArgvW-compatible escaping rules.
        var quoted = new StringBuilder(value.Length + 4);
        quoted.Append('"');
        var pendingBackslashes = 0;

        foreach (var ch in value)
        {
            if (ch == '\\')
            {
                pendingBackslashes++;
                continue;
            }

            if (ch == '"')
            {
                quoted.Append('\\', pendingBackslashes * 2 + 1);
                quoted.Append('"');
                pendingBackslashes = 0;
                continue;
            }

            if (pendingBackslashes > 0)
            {
                quoted.Append('\\', pendingBackslashes);
                pendingBackslashes = 0;
            }

            quoted.Append(ch);
        }

        if (pendingBackslashes > 0)
            quoted.Append('\\', pendingBackslashes * 2);

        quoted.Append('"');
        return quoted.ToString();
    }

    /// <summary>
    /// Append a quoted string to StringBuilder.
    /// </summary>
    public static StringBuilder AppendQuoted(this StringBuilder sb, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return sb;

        return sb.Append(' ').Append(QuoteForWindowsArgument(value));
    }

    /// <summary>
    /// Append a flag and quoted value if the value is not empty.
    /// </summary>
    public static StringBuilder AppendIfNotEmpty(this StringBuilder sb, string flag, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            sb.Append($" {flag}").AppendQuoted(value);
        }
        return sb;
    }

    /// <summary>
    /// Append a flag if the condition is true.
    /// </summary>
    public static StringBuilder AppendIfTrue(this StringBuilder sb, string flag, bool condition)
    {
        if (condition)
        {
            sb.Append($" {flag}");
        }
        return sb;
    }
}
