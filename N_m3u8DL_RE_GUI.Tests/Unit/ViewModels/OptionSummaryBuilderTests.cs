#nullable enable
using System.Text.RegularExpressions;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.ViewModels;

[Collection("LocalizationSharedState")]
public class OptionSummaryBuilderTests
{
    private static AppConfigState State(params (string Key, string Value)[] entries)
    {
        var state = new AppConfigState();
        foreach (var (key, value) in entries)
            state.Set(key, value);
        return state;
    }

    private static string Build(OptionSection section, AppConfigState state, int changedInSection = 0)
    {
        LanguageService.Default.SetLanguage("en-US");
        return OptionSummaryBuilder.Build(section, state, changedInSection);
    }

    [Fact]
    public void Download_DefaultTemp()
    {
        Assert.Equal("Default temp folder · subtitles as SRT",
            Build(OptionSection.Download, State(("TmpDir", ""), ("字幕格式", "SRT"))));
    }

    [Fact]
    public void Download_CustomTemp()
    {
        Assert.Equal(@"Temp folder D:\tmp · subtitles as VTT",
            Build(OptionSection.Download, State(("TmpDir", @"D:\tmp"), ("字幕格式", "VTT"))));
    }

    [Fact]
    public void Network_ThreadsRetriesHeaders()
    {
        var state = State(("最大线程", "16"), ("重试次数", "3"));
        state.SetEncodedBase64("请求头", "Referer: https://example.com/\nUser-Agent: test\nCookie: a=1");

        Assert.Equal("16 threads · 3 retries · 3 headers", Build(OptionSection.Network, state));
    }

    [Fact]
    public void Network_Proxy_EmptyPartsDropped()
    {
        var state = State(("最大线程", ""), ("重试次数", ""));
        state.SetEncodedBase64("代理", "http://127.0.0.1:8080");

        Assert.Equal("Proxy", Build(OptionSection.Network, state));
    }

    [Fact]
    public void Security_NoKeys()
    {
        Assert.Equal("No keys · decrypt with mp4decrypt",
            Build(OptionSection.Security, State(("DecryptionEngine", "0"))));
    }

    [Fact]
    public void Security_KeysSet()
    {
        Assert.Equal("Keys set · decrypt with shaka-packager",
            Build(OptionSection.Security, State(("KeyTextFile", @"C:\keys.txt"), ("DecryptionEngine", "1"))));
    }

    [Fact]
    public void Media_Defaults()
    {
        Assert.Equal("Automatic track choice · no mux",
            Build(OptionSection.Media, State(("MuxAfterDone", "0"), ("MuxFormat", "mp4"))));
    }

    [Fact]
    public void Media_TracksAndMux()
    {
        Assert.Equal("Audio eng|jpn · subtitles eng · mux to mkv",
            Build(OptionSection.Media, State(("SelectAudio", "eng|jpn"), ("SelectSubtitle", "eng"), ("MuxAfterDone", "1"), ("MuxFormat", "mkv"))));
    }

    [Fact]
    public void Live_UsesTheChangedCount()
    {
        Assert.Equal("Used only for live streams", Build(OptionSection.Live, State(("LiveKeepSegments", "1")), 0));
        Assert.Equal("1 live setting set", Build(OptionSection.Live, State(), 1));
        Assert.Equal("2 live settings set", Build(OptionSection.Live, State(), 2));
    }

    [Fact]
    public void Advanced_UsesTheChangedCount()
    {
        Assert.Equal("Defaults", Build(OptionSection.Advanced, State(("WriteMetaJson", "1")), 0));
        Assert.Equal("1 setting set", Build(OptionSection.Advanced, State(), 1));
        Assert.Equal("3 settings set", Build(OptionSection.Advanced, State(), 3));
    }

    [Fact]
    public void Cloudflare_Off()
    {
        Assert.Equal("Off · turns on when Cloudflare is detected",
            Build(OptionSection.Cloudflare, State(("BypassCloudflare", "0"), ("AutoCfFallback", "1"))));
    }

    [Fact]
    public void Cloudflare_OffWithoutAutomaticFallback_PromisesNothing()
    {
        Assert.Equal("Off", Build(OptionSection.Cloudflare, State(("BypassCloudflare", "0"), ("AutoCfFallback", "0"))));
    }

    [Fact]
    public void BlankValues_AreDropped_AndTheLineStartsWithACapital()
    {
        Assert.Equal("Subtitles eng · no mux",
            Build(OptionSection.Media, State(("SelectAudio", "   "), ("SelectSubtitle", "eng"))));
        Assert.Equal("Default temp folder", Build(OptionSection.Download, State(("TmpDir", "  "), ("字幕格式", " "))));
        Assert.Equal(string.Empty, Build(OptionSection.Network, State(("最大线程", " "), ("重试次数", ""))));
    }

    [Fact]
    public void Cloudflare_On()
    {
        Assert.Equal("On", Build(OptionSection.Cloudflare, State(("BypassCloudflare", "1"))));
    }

    [Fact]
    public void Summaries_FollowTheLanguage()
    {
        var state = State(("最大线程", "16"), ("重试次数", "3"), ("字幕格式", "SRT"), ("BypassCloudflare", "0"),
            ("AutoCfFallback", "1"), ("DecryptionEngine", "0"), ("KeyTextFile", "k.txt"), ("SelectAudio", "jpn"),
            ("MuxAfterDone", "1"), ("MuxFormat", "mkv"));
        state.SetEncodedBase64("代理", "http://127.0.0.1:8080");
        state.SetEncodedBase64("请求头", "Referer: https://example.com/");
        try
        {
            foreach (var language in new[] { "zh-CN", "zh-TW" })
            foreach (var section in System.Enum.GetValues<OptionSection>())
            foreach (var changed in new[] { 0, 1, 2 })
            {
                var english = Build(section, state, changed);
                LanguageService.Default.SetLanguage(language);
                var chinese = OptionSummaryBuilder.Build(section, state, changed);

                Assert.NotEqual(english, chinese);
                // Tool names, formats, track codes and "Cloudflare" stay as they are; every rule word is translated.
                var leftover = Regex.Replace(chinese, "Cloudflare|SRT|mp4decrypt|mkv|jpn", string.Empty);
                Assert.DoesNotMatch("[A-Za-z]{2,}", leftover);
            }
        }
        finally
        {
            LanguageService.Default.SetLanguage("en-US");
        }
    }
}
