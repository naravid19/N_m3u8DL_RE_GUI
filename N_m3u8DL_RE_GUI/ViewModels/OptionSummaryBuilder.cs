#nullable enable
using System.Collections.Generic;
using N_m3u8DL_RE_GUI.Core.Capture;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>
/// One-line summary of an Options section for the Options column on New download,
/// built from the saved-config view of the form (<see cref="MainWindowConfigMapper.Capture"/>).
/// </summary>
public static class OptionSummaryBuilder
{
    private const string Separator = " · ";

    // Index order of Combo_DecryptionEngine; these are tool names, never translated.
    private static readonly string[] DecryptionEngines = ["mp4decrypt", "shaka-packager", "ffmpeg"];

    /// <param name="changedInSection">
    /// How many of the section's options differ from their defaults. Live and Advanced summarise
    /// with it, because several of their defaults are on (for example LiveKeepSegments).
    /// </param>
    public static string Build(OptionSection section, AppConfigState s, int changedInSection)
    {
        var parts = new List<string>();
        switch (section)
        {
            case OptionSection.Download:
                var tmpDir = s.Get("TmpDir").Trim();
                parts.Add(tmpDir.Length == 0
                    ? Text("Str_SummaryDefaultTemp", "Default temp folder")
                    : Text("Str_SummaryTempFolder", "Temp folder {0}", tmpDir));
                AddIfSet(parts, s.Get("字幕格式"), "Str_SummarySubtitlesAs", "subtitles as {0}");
                break;

            case OptionSection.Network:
                AddIfSet(parts, s.Get("最大线程"), "Str_SummaryThreads", "{0} threads");
                AddIfSet(parts, s.Get("重试次数"), "Str_SummaryRetries", "{0} retries");
                var headerCount = HeaderParser.Parse(s.GetDecodedBase64("请求头")).Count;
                if (headerCount > 0)
                    parts.Add(Text("Str_SummaryHeaders", "{0} headers", headerCount));
                if (!string.IsNullOrWhiteSpace(s.GetDecodedBase64("代理")))
                    parts.Add(Text("Str_SummaryProxy", "proxy"));
                break;

            case OptionSection.Security:
                var hasKeys = !string.IsNullOrWhiteSpace(s.Get("CustomHLSKey")) || !string.IsNullOrWhiteSpace(s.Get("KeyTextFile"));
                parts.Add(hasKeys ? Text("Str_SummaryKeysSet", "Keys set") : Text("Str_SummaryNoKeys", "No keys"));
                if (s.GetInt("DecryptionEngine") is int engine && engine >= 0 && engine < DecryptionEngines.Length)
                    parts.Add(Text("Str_SummaryDecryptWith", "decrypt with {0}", DecryptionEngines[engine]));
                break;

            case OptionSection.Media:
                AddIfSet(parts, s.Get("SelectAudio"), "Str_SummaryAudio", "Audio {0}");
                AddIfSet(parts, s.Get("SelectSubtitle"), "Str_SummarySubtitles", "subtitles {0}");
                if (parts.Count == 0)
                    parts.Add(Text("Str_SummaryAutoTracks", "Automatic track choice"));
                parts.Add(s.GetBool("MuxAfterDone")
                    ? Text("Str_SummaryMuxTo", "mux to {0}", s.Get("MuxFormat"))
                    : Text("Str_SummaryNoMux", "no mux"));
                break;

            case OptionSection.Live:
                parts.Add(changedInSection switch
                {
                    0 => Text("Str_SummaryLiveOnly", "Used only for live streams"),
                    1 => Text("Str_SummaryLiveSetOne", "1 live setting set"),
                    _ => Text("Str_SummaryLiveSet", "{0} live settings set", changedInSection)
                });
                break;

            case OptionSection.Advanced:
                parts.Add(changedInSection switch
                {
                    0 => Text("Str_SummaryDefaults", "Defaults"),
                    1 => Text("Str_SummarySettingsSetOne", "1 setting set"),
                    _ => Text("Str_SummarySettingsSet", "{0} settings set", changedInSection)
                });
                break;

            case OptionSection.Cloudflare:
                // "Turns on when detected" is only true while the automatic fallback (Advanced) is on.
                parts.Add(s.GetBool("BypassCloudflare")
                    ? Text("Str_SummaryCfOn", "On")
                    : s.GetBool("AutoCfFallback")
                        ? Text("Str_SummaryCfOff", "Off · turns on when Cloudflare is detected")
                        : Text("Str_SummaryCfOffManual", "Off"));
                break;
        }
        var summary = string.Join(Separator, parts);
        // A dropped first part can leave a lower-case start ("proxy", "subtitles eng").
        return summary.Length > 0 && char.IsLower(summary[0])
            ? char.ToUpperInvariant(summary[0]) + summary[1..]
            : summary;
    }

    private static void AddIfSet(List<string> parts, string value, string key, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
            parts.Add(Text(key, fallback, value.Trim()));
    }

    private static string Text(string key, string fallback, params object[] args)
    {
        var template = LanguageService.Default.GetString(key, fallback);
        return args.Length == 0 ? template : string.Format(template, args);
    }
}
