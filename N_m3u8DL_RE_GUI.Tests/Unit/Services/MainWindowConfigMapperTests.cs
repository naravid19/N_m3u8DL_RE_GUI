#nullable enable
using N_m3u8DL_RE_GUI.Services;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

[Collection("LocalizationSharedState")]
public class MainWindowConfigMapperTests
{
    [Fact]
    public void ResolveMuxImport_ShouldPreferMuxImportAndFallbackToMuxJson()
    {
        var state = new AppConfigState();
        state.Set("MuxImport", @"C:\new\mux.json");
        state.Set("MuxJson", @"C:\legacy\mux.json");

        var resolved = MainWindowConfigMapper.ResolveMuxImport(state);

        Assert.Equal(@"C:\new\mux.json", resolved);
    }

    [Fact]
    public void ResolveMuxImport_ShouldUseLegacyKey_WhenNewKeyIsMissing()
    {
        var state = new AppConfigState();
        state.Set("MuxJson", @"C:\legacy\mux.json");

        var resolved = MainWindowConfigMapper.ResolveMuxImport(state);

        Assert.Equal(@"C:\legacy\mux.json", resolved);
    }

    [Fact]
    public void ResolveMuxImport_ShouldReturnEmpty_WhenBothMissing()
    {
        var state = new AppConfigState();

        var resolved = MainWindowConfigMapper.ResolveMuxImport(state);

        Assert.Equal(string.Empty, resolved);
    }

    [Fact]
    public void ResolveCustomHlsIv_ShouldPreferCustomKeyAndFallbackToLegacyIv()
    {
        var state = new AppConfigState();
        state.Set("CustomHLSIv", "NEW_IV");
        state.Set("IV", "LEGACY_IV");

        var resolved = MainWindowConfigMapper.ResolveCustomHlsIv(state);

        Assert.Equal("NEW_IV", resolved);
    }

    [Fact]
    public void ResolveCustomHlsIv_ShouldUseLegacyKey_WhenNewKeyIsMissing()
    {
        var state = new AppConfigState();
        state.Set("IV", "LEGACY_IV");

        var resolved = MainWindowConfigMapper.ResolveCustomHlsIv(state);

        Assert.Equal("LEGACY_IV", resolved);
    }

    [Fact]
    public void ResolveCustomHlsIv_ShouldReturnEmpty_WhenBothMissing()
    {
        var state = new AppConfigState();

        var resolved = MainWindowConfigMapper.ResolveCustomHlsIv(state);

        Assert.Equal(string.Empty, resolved);
    }

    [Fact]
    public void ResolveCustomHlsIv_ShouldStillReadConfigsWrittenBeforeTheIvDuplicateWasDropped()
    {
        // Old configs have only "IV"; new ones have only "CustomHLSIv". Both must load.
        var legacyOnly = new AppConfigState();
        legacyOnly.Set("IV", "00112233445566778899aabbccddeeff");
        Assert.Equal("00112233445566778899aabbccddeeff", MainWindowConfigMapper.ResolveCustomHlsIv(legacyOnly));

        var modernOnly = new AppConfigState();
        modernOnly.Set("CustomHLSIv", "ffeeddccbbaa99887766554433221100");
        Assert.Equal("ffeeddccbbaa99887766554433221100", MainWindowConfigMapper.ResolveCustomHlsIv(modernOnly));
    }

    [Theory]
    [InlineData("zh-CN")]
    [InlineData("zh-TW")]
    [InlineData("en-US")]
    public void ResolveGuiLanguage_WhenConfigHasExplicitLanguage_ReturnsConfiguredLanguage(string expectedLang)
    {
        var state = new AppConfigState();
        state.Set("GuiLanguage", expectedLang);

        var resolved = MainWindowConfigMapper.ResolveGuiLanguage(state);

        Assert.Equal(expectedLang, resolved);
    }

    [Theory]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("zh-Hans-SG", "zh-CN")]
    [InlineData("zh-CHS", "zh-CN")]
    public void DetectLanguage_WhenCultureIsSimplifiedChinese_DetectsZhCN(string cultureName, string expected)
    {
        var culture = new System.Globalization.CultureInfo(cultureName);
        var detected = MainWindowConfigMapper.DetectLanguage(culture);
        Assert.Equal(expected, detected);
    }

    [Theory]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("zh-HK", "zh-TW")]
    [InlineData("zh-MO", "zh-TW")]
    [InlineData("zh-Hant", "zh-TW")]
    [InlineData("zh-Hant-TW", "zh-TW")]
    [InlineData("zh-Hant-HK", "zh-TW")]
    [InlineData("zh-CHT", "zh-TW")]
    public void DetectLanguage_WhenCultureIsTraditionalChinese_DetectsZhTW(string cultureName, string expected)
    {
        var culture = new System.Globalization.CultureInfo(cultureName);
        var detected = MainWindowConfigMapper.DetectLanguage(culture);
        Assert.Equal(expected, detected);
    }

    [Theory]
    [InlineData("en-US", "en-US")]
    [InlineData("en-GB", "en-US")]
    [InlineData("ja-JP", "en-US")]
    [InlineData("ko-KR", "en-US")]
    [InlineData("fr-FR", "en-US")]
    [InlineData("de-DE", "en-US")]
    public void DetectLanguage_WhenCultureIsOther_DefaultsToEnUS(string cultureName, string expected)
    {
        var culture = new System.Globalization.CultureInfo(cultureName);
        var detected = MainWindowConfigMapper.DetectLanguage(culture);
        Assert.Equal(expected, detected);
    }

    [Fact]
    public void ResolveGuiLanguage_WhenConfigIsEmpty_UsesAutoDetection()
    {
        var state = new AppConfigState();
        var culture = new System.Globalization.CultureInfo("zh-TW");

        var resolved = MainWindowConfigMapper.ResolveGuiLanguage(state, culture);

        Assert.Equal("zh-TW", resolved);
    }

    [Fact]
    public void RestoreCheckBox_WhenConfigValueIsMissing_PreservesInitialCheckedState()
    {
        RunInSta(() =>
        {
            var cb = new System.Windows.Controls.CheckBox { IsChecked = true };
            MainWindowConfigMapper.RestoreCheckBox(cb, "");
            Assert.True(cb.IsChecked);
        });
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void RestoreCheckBox_WhenConfigValueIsPresent_SetsCheckedState(string value, bool expected)
    {
        RunInSta(() =>
        {
            var cb = new System.Windows.Controls.CheckBox { IsChecked = !expected };
            MainWindowConfigMapper.RestoreCheckBox(cb, value);
            Assert.Equal(expected, cb.IsChecked);
        });
    }

    [Fact]
    public void AutoCheckNReUpdate_Roundtrip_PersistsAndRestores()
    {
        RunInSta(() =>
        {
            var state = new AppConfigState();
            state.Set("AutoCheckNReUpdate", "1");
            var cb = new System.Windows.Controls.CheckBox { IsChecked = false };

            MainWindowConfigMapper.RestoreCheckBox(cb, state.Get("AutoCheckNReUpdate"));
            Assert.True(cb.IsChecked);

            state.Set("AutoCheckNReUpdate", "0");
            MainWindowConfigMapper.RestoreCheckBox(cb, state.Get("AutoCheckNReUpdate"));
            Assert.False(cb.IsChecked);

            // Missing key in legacy config should keep default checked
            var legacyState = new AppConfigState();
            var defaultCheckedCb = new System.Windows.Controls.CheckBox { IsChecked = true };
            MainWindowConfigMapper.RestoreCheckBox(defaultCheckedCb, legacyState.Get("AutoCheckNReUpdate"));
            Assert.True(defaultCheckedCb.IsChecked);
        });
    }

    [Theory]
    [InlineData("0", "1")]
    [InlineData("12", "8")]
    [InlineData("5", "5")]
    public void SettingsConcurrencyBox_ShowsClampedValueOnLostFocus_AndExplainsWhileTyping(string typed, string shown)
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                window.TextBox_MaxConcurrentJobs.Text = typed;

                var help = window.TextBlock_MaxConcurrentJobsHelp.Text;
                if (typed == shown)
                    Assert.DoesNotContain("counts as", help);
                else
                    Assert.Contains($"{typed} counts as {shown}", help);

                window.TextBox_MaxConcurrentJobs.RaiseEvent(
                    new System.Windows.RoutedEventArgs(System.Windows.UIElement.LostFocusEvent));

                Assert.Equal(shown, window.TextBox_MaxConcurrentJobs.Text);
                Assert.DoesNotContain("counts as", window.TextBlock_MaxConcurrentJobsHelp.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    private static void RunInSta(System.Action action)
    {
        System.Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (System.Exception e) when (NoteFailure(e)) { ex = e; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (ex != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
    }

    [Fact]
    public void CookiesFileAndLiveIdleTimeout_RestoreTextBox_RestoresValue()
    {
        RunInSta(() =>
        {
            var state = new AppConfigState();
            state.Set("CookiesFile", @"C:\path\to\cookies.txt");
            state.Set("LiveIdleTimeout", "45");

            var cookiesTb = new System.Windows.Controls.TextBox();
            var idleTb = new System.Windows.Controls.TextBox();

            MainWindowConfigMapper.RestoreTextBox(cookiesTb, state.Get("CookiesFile"));
            MainWindowConfigMapper.RestoreTextBox(idleTb, state.Get("LiveIdleTimeout"));

            Assert.Equal(@"C:\path\to\cookies.txt", cookiesTb.Text);
            Assert.Equal("45", idleTb.Text);

            // Empty in state should not overwrite existing value
            var emptyState = new AppConfigState();
            MainWindowConfigMapper.RestoreTextBox(cookiesTb, emptyState.Get("CookiesFile"));
            Assert.Equal(@"C:\path\to\cookies.txt", cookiesTb.Text);
        });
    }

    [Fact]
    public void Plan3Controls_RestoreTextBox_RestoresValues()
    {
        RunInSta(() =>
        {
            var state = new AppConfigState();
            state.Set("LiveCatchup", "01:00:00");
            state.Set("NetworkInterface", "eth0");
            state.Set("VodDropParts", "0,2-4");

            var liveCatchupTb = new System.Windows.Controls.TextBox();
            var interfaceTb = new System.Windows.Controls.TextBox();
            var dropPartsTb = new System.Windows.Controls.TextBox();

            MainWindowConfigMapper.RestoreTextBox(liveCatchupTb, state.Get("LiveCatchup"));
            MainWindowConfigMapper.RestoreTextBox(interfaceTb, state.Get("NetworkInterface"));
            MainWindowConfigMapper.RestoreTextBox(dropPartsTb, state.Get("VodDropParts"));

            Assert.Equal("01:00:00", liveCatchupTb.Text);
            Assert.Equal("eth0", interfaceTb.Text);
            Assert.Equal("0,2-4", dropPartsTb.Text);

            // Empty in state should not overwrite existing value
            var emptyState = new AppConfigState();
            MainWindowConfigMapper.RestoreTextBox(liveCatchupTb, emptyState.Get("LiveCatchup"));
            Assert.Equal("01:00:00", liveCatchupTb.Text);
        });
    }

    [Fact]
    public void UpstreamFlags_CaptureAndRestore_Roundtrip()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            MainWindow? targetWindow = null;
            try
            {
                window = new MainWindow();
                window.TextBox_CookiesFile.Text = @"C:\cookies.txt";
                window.TextBox_LiveIdleTimeout.Text = "60";
                window.TextBox_LiveCatchup.Text = "01:00:00";
                window.TextBox_NetworkInterface.Text = "eth0";
                window.TextBox_VodDropParts.Text = "0,2-4";
                window.TextBox_MaxConcurrentJobs.Text = "3";

                var state = MainWindowConfigMapper.Capture(window);

                Assert.Equal(@"C:\cookies.txt", state.Get("CookiesFile"));
                Assert.Equal("60", state.Get("LiveIdleTimeout"));
                Assert.Equal("01:00:00", state.Get("LiveCatchup"));
                Assert.Equal("eth0", state.Get("NetworkInterface"));
                Assert.Equal("0,2-4", state.Get("VodDropParts"));
                Assert.Equal("3", state.Get("MaxConcurrentJobs"));

                targetWindow = new MainWindow();
                MainWindowConfigMapper.Restore(targetWindow, state);

                Assert.Equal(@"C:\cookies.txt", targetWindow.TextBox_CookiesFile.Text);
                Assert.Equal("60", targetWindow.TextBox_LiveIdleTimeout.Text);
                Assert.Equal("01:00:00", targetWindow.TextBox_LiveCatchup.Text);
                Assert.Equal("eth0", targetWindow.TextBox_NetworkInterface.Text);
                Assert.Equal("0,2-4", targetWindow.TextBox_VodDropParts.Text);
                Assert.Equal("3", targetWindow.TextBox_MaxConcurrentJobs.Text);
            }
            finally
            {
                window?.Close();
                targetWindow?.Close();
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("1", 1)]
    [InlineData("8", 8)]
    [InlineData("0", 1)]   // clamped to 1
    [InlineData("10", 8)]  // clamped to 8
    [InlineData("-5", 1)]  // clamped to 1
    [InlineData("", 2)]    // default
    [InlineData(null, 2)]  // default
    [InlineData("abc", 2)] // invalid -> default
    public void ResolveMaxConcurrentJobs_ClampsBetween1And8(string? raw, int expected)
    {
        var state = new AppConfigState();
        if (raw != null)
            state.Set("MaxConcurrentJobs", raw);

        var resolved = MainWindowConfigMapper.ResolveMaxConcurrentJobs(state);
        Assert.Equal(expected, resolved);
    }

    [Theory]
    [InlineData("0", 1)]
    [InlineData("12", 8)]
    [InlineData("1", 1)]
    [InlineData("8", 8)]
    [InlineData("abc", 2)]
    [InlineData("not-a-number", 2)]
    [InlineData("", 2)]
    [InlineData(null, 2)]
    public void ResolveMaxConcurrentJobs_PureStringInput_ClampsAndDefaultsExpectedValues(string? raw, int expected)
    {
        var resolved = MainWindowConfigMapper.ResolveMaxConcurrentJobs(raw);
        Assert.Equal(expected, resolved);
    }

    [Theory]
    [InlineData("Light", "Light")]
    [InlineData("light", "Light")]
    [InlineData("Dark", "Dark")]
    [InlineData("dark", "Dark")]
    [InlineData("", "Dark")]
    [InlineData(null, "Dark")]
    [InlineData("invalid", "Dark")]
    public void ResolveTheme_ShouldReturnExpectedTheme(string? savedTheme, string expected)
    {
        var state = new AppConfigState();
        if (savedTheme != null)
            state.Set("Theme", savedTheme);

        var resolved = MainWindowConfigMapper.ResolveTheme(state);

        Assert.Equal(expected, resolved);
    }
    [Fact]
    public void FullConfig_RestoreThenCapture_RoundtripsIdentically()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window1 = null;
            MainWindow? window2 = null;
            try
            {
                window1 = new MainWindow();

                // Populate all mapped controls with non-default distinct test values
                window1.TextBox_EXE.Text = @"C:\tools\test_re.exe";
                window1.TextBox_WorkDir.Text = @"D:\downloads\test_dir";
                window1.TextBox_Proxy.Text = "http://127.0.0.1:8888";
                window1.TextBox_Headers.Text = "User-Agent: TestAgent";
                window1.CheckBox_Del.IsChecked = true;
                window1.CheckBox_BinaryMerge.IsChecked = true;
                window1.CheckBox_ParserOnly.IsChecked = true;
                window1.CheckBox_DisableDate.IsChecked = true;
                window1.TextBox_Max.Text = "16";
                window1.TextBox_Retry.Text = "5";
                window1.TextBox_Timeout.Text = "45";
                window1.TextBox_MaxSpeed.Text = "10M";
                window1.CheckBox_DisableMerge.IsChecked = true;
                window1.CheckBox_DisableProxy.IsChecked = true;
                window1.CheckBox_AudioOnly.IsChecked = true;
                window1.CheckBox_DisableCheck.IsChecked = true;
                window1.CheckBox_Concurrent.IsChecked = true;
                window1.CheckBox_SubOnly.IsChecked = true;
                window1.CheckBox_AutoSubFix.IsChecked = true;
                window1.CheckBox_AutoSelect.IsChecked = true;
                window1.Combo_SubFormat.SelectedIndex = 1;
                window1.CheckBox_MuxAfterDone.IsChecked = false; // on in a new window, so only off proves the restore
                window1.Combo_MuxFormat.SelectedIndex = 1;
                window1.Combo_Muxer.SelectedIndex = 1;
                window1.TextBox_MuxBinPath.Text = @"C:\tools\ffmpeg.exe";
                window1.CheckBox_MuxKeepFiles.IsChecked = true;
                window1.CheckBox_MuxSkipSub.IsChecked = true;
                window1.TextBox_MuxJson.Text = @"C:\configs\mux.json";
                window1.CheckBox_LivePerformAsVod.IsChecked = true;
                window1.CheckBox_LiveRealTimeMerge.IsChecked = false; // the same
                window1.CheckBox_LiveKeepSegments.IsChecked = true;
                window1.CheckBox_LivePipeMux.IsChecked = true;
                window1.CheckBox_LiveFixVttByAudio.IsChecked = true;
                window1.TextBox_LiveRecordLimit.Text = "01:30:00";
                window1.TextBox_LiveWaitTime.Text = "15";
                window1.TextBox_LiveTakeCount.Text = "20";
                window1.TextBox_LiveIdleTimeout.Text = "50";
                window1.TextBox_LiveCatchup.Text = "00:45:00";
                window1.TextBox_SelectVideo.Text = "res=1080*";
                window1.TextBox_SelectAudio.Text = "lang=en";
                window1.TextBox_SelectSubtitle.Text = "lang=en";
                window1.TextBox_DropVideo.Text = "res=720*";
                window1.TextBox_DropAudio.Text = "lang=fr";
                window1.TextBox_DropSubtitle.Text = "lang=fr";
                window1.Combo_DecryptionEngine.SelectedIndex = 1;
                window1.Combo_CustomHLSMethod.SelectedIndex = 1;
                window1.TextBox_DecryptionBinPath.Text = @"C:\tools\mp4decrypt.exe";
                window1.TextBox_KeyTextFile.Text = @"C:\keys.txt";
                window1.CheckBox_MP4RealTimeDecryption.IsChecked = true;
                window1.TextBox_SavePattern.Text = "test_pattern";
                window1.TextBox_FFmpegPath.Text = @"C:\ffmpeg\bin\ffmpeg.exe";
                window1.TextBox_AdKeyword.Text = "advertisement";
                window1.Combo_LogLevel.SelectedIndex = 2;
                window1.Combo_UILanguage.SelectedIndex = 1;
                window1.CheckBox_AppendUrlParams.IsChecked = true;
                window1.CheckBox_NoLog.IsChecked = true;
                window1.CheckBox_WriteMetaJson.IsChecked = true;
                window1.CheckBox_UseFFmpegConcat.IsChecked = true;
                window1.CheckBox_AllowHlsMultiExtMap.IsChecked = true;
                window1.CheckBox_DisableUpdateCheck.IsChecked = true;
                window1.CheckBox_AutoCheckGuiUpdate.IsChecked = false;
                window1.CheckBox_AutoCheckNReUpdate.IsChecked = false;
                window1.TextBox_TmpDir.Text = @"D:\temp_dir";
                window1.TextBox_CustomHLSKey.Text = "0011223344556677";
                window1.TextBox_IV.Text = "8899aabbccddeeff";
                window1.TextBox_UrlProcessorArgs.Text = "--custom-flag";
                window1.TextBox_TaskStartAt.Text = "2026-11-06 23:00:00";
                window1.TextBox_CookiesFile.Text = @"C:\cookies.txt";
                window1.TextBox_NetworkInterface.Text = "eth0";
                window1.TextBox_VodDropParts.Text = "0,2-4";
                window1.CheckBox_ForceAnsiConsole.IsChecked = true;
                window1.TextBox_LogFilePath.Text = @"C:\logs\test.log";
                window1.CheckBox_BypassCF.IsChecked = true;
                window1.CheckBox_AutoRetry.IsChecked = true;
                window1.CheckBox_AutoCfFallback.IsChecked = true;
                window1.CheckBox_AllowMissingSegments.IsChecked = true;
                window1.Combo_GuiLanguage.SelectedIndex = 1;
                window1.Combo_Theme.SelectedIndex = 1;
                window1.TextBox_MaxConcurrentJobs.Text = "5";

                // Capture initial state
                var initialCaptured = MainWindowConfigMapper.Capture(window1);
                var initialDict = initialCaptured.Entries;

                // Both windows would agree if Capture dropped a key, so check the moved controls by name.
                Assert.Equal("Light", initialDict["Theme"]);
                Assert.Equal("zh-CN", initialDict["GuiLanguage"]);
                Assert.Equal("5", initialDict["MaxConcurrentJobs"]);

                // Restore into a fresh window2
                window2 = new MainWindow();
                MainWindowConfigMapper.Restore(window2, initialCaptured);

                // Capture from window2
                var roundtripCaptured = MainWindowConfigMapper.Capture(window2);
                var roundtripDict = roundtripCaptured.Entries;

                // Assert exact dictionary match
                Assert.Equal(initialDict.Count, roundtripDict.Count);
                foreach (var kvp in initialDict)
                {
                    Assert.True(roundtripDict.ContainsKey(kvp.Key), $"Missing key after roundtrip: {kvp.Key}");
                    Assert.Equal(kvp.Value, roundtripDict[kvp.Key]);
                }
            }
            finally
            {
                window1?.Close();
                window2?.Close();
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

}
