#nullable enable
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class NewDownloadViewsTests
{
    private static void RunInSta(Action action)
    {
        Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (Exception e) when (NoteFailure(e)) { ex = e; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (ex != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
    }

    private static bool IsDescendantOf(DependencyObject? leaf, DependencyObject? ancestor)
    {
        if (leaf == null || ancestor == null)
            return false;

        var current = leaf;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;

            DependencyObject? parent = LogicalTreeHelper.GetParent(current);
            if (parent == null && (current is Visual || current is Visual3D))
                parent = VisualTreeHelper.GetParent(current);
            current = parent;
        }
        return false;
    }

    [Theory]
    [InlineData(OptionSection.Network, "CheckBox_BypassCF")]
    [InlineData(OptionSection.Live, "TextBox_LiveRecordLimit")]
    public void OptionsOfTheOpenTab_AreInTheAccessibilityTree(OptionSection section, string control)
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                window = new MainWindow();
                window.NavigateTo(ShellPage.NewDownload);
                window.ShowOptionsView(section);
                UiRender.Layout(window, 1120, 760);

                // WPF finds a tab's content by the template name PART_SelectedContentHost. Without
                // it a screen reader hears the tab names and none of the options.
                Assert.Contains(control, AutomationIds(
                    System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(window.TabControl_Main)));
            }
            finally
            {
                CloseForGood(window);
            }
        });

        static System.Collections.Generic.IEnumerable<string> AutomationIds(System.Windows.Automation.Peers.AutomationPeer peer) =>
            (peer.GetChildren() ?? new()).SelectMany(AutomationIds).Prepend(peer.GetAutomationId());
    }

    [Fact]
    public void SectionRow_OpensOptionsViewOnItsTab()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                window.ShowOptionsView(OptionSection.Media);

                Assert.Equal(Visibility.Visible, window.Grid_OptionsView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_ComposeView.Visibility);
                Assert.Equal(3, window.TabControl_Main.SelectedIndex);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData(OptionSection.Download, "Icon.Download")]
    [InlineData(OptionSection.Network, "Icon.Language")]
    [InlineData(OptionSection.Security, "Icon.Lock")]
    [InlineData(OptionSection.Media, "Icon.SmartDisplay")]
    [InlineData(OptionSection.Live, "Icon.Sensors")]
    [InlineData(OptionSection.Advanced, "Icon.Settings")]
    [InlineData(OptionSection.Cloudflare, "Icon.Language")]
    public void ClickingASectionRow_OpensTheTabWithItsIcon(OptionSection section, string tabIconKey)
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // Goes through the row's XAML Tag and Click wiring, not ShowOptionsView directly.
                var row = Assert.IsType<System.Windows.Controls.Button>(window.FindName($"Button_OptionSection_{section}"));
                row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, row));

                Assert.Equal(Visibility.Visible, window.Grid_OptionsView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_ComposeView.Visibility);
                // Each tab header carries its own icon (StaticResource, resolved without showing the window).
                var tab = Assert.IsType<System.Windows.Controls.TabItem>(window.TabControl_Main.SelectedItem);
                var headerIcon = ((System.Windows.Controls.Panel)tab.Header).Children.OfType<System.Windows.Shapes.Path>().Single();
                Assert.Same(window.FindResource(tabIconKey), headerIcon.Data);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void StartWithAnEmptyLink_FromTheOptionsView_ShowsTheFormWithTheLinkError()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                window.NavigateTo(ShellPage.NewDownload);
                // Any existing file passes the engine check, which would otherwise open a MessageBox.
                window.TextBox_EXE.Text = typeof(NewDownloadViewsTests).Assembly.Location;
                window.TextBox_URL.Text = string.Empty;
                window.Button_GO.IsEnabled = true;
                window.ShowOptionsView(OptionSection.Network);

                window.Button_GO.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, window.Button_GO));

                Assert.Equal(Visibility.Visible, window.Grid_ComposeView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_OptionsView.Visibility);
                Assert.Equal(Visibility.Visible, window.TextBlock_URLError.Visibility);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void Cloudflare_OpensNetworkTab()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                window.ShowOptionsView(OptionSection.Cloudflare);

                Assert.Equal(Visibility.Visible, window.Grid_OptionsView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_ComposeView.Visibility);
                Assert.Equal(1, window.TabControl_Main.SelectedIndex);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void Back_ReturnsToTheForm()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                window.ShowOptionsView(OptionSection.Download);
                Assert.Equal(Visibility.Visible, window.Grid_OptionsView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_ComposeView.Visibility);

                window.ShowComposeView();
                Assert.Equal(Visibility.Visible, window.Grid_ComposeView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_OptionsView.Visibility);

                // Leaving New download always returns to the compose view.
                window.ShowOptionsView(OptionSection.Security);
                window.NavigateTo(ShellPage.Downloads);
                Assert.Equal(Visibility.Visible, window.Grid_ComposeView.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_OptionsView.Visibility);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void StartAndStop_SitInTheCommandBar()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                Assert.True(IsDescendantOf(window.Button_GO, window.Border_CommandBar),
                    "Button_GO must be a descendant of Border_CommandBar");
                Assert.True(IsDescendantOf(window.Button_Stop, window.Border_CommandBar),
                    "Button_Stop must be a descendant of Border_CommandBar");
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void AltG_StartsLikeAltS()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var altG = window.InputBindings.OfType<KeyBinding>()
                    .FirstOrDefault(kb => kb.Key == Key.G && kb.Modifiers == ModifierKeys.Alt);
                Assert.NotNull(altG);
                Assert.Same(MainWindow.StartDownloadRoutedCommand, altG.Command);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    /// <summary>
    /// Builds an unshown MainWindow in en-US on an STA thread. The window is never shown:
    /// Loaded would read the real config and the capture inbox.
    /// </summary>
    private static void WithWindow(Action<MainWindow> body)
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                body(window);
            }
            finally
            {
                window.Close();
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    private static string? TabStatus(MainWindow window, OptionSection section) =>
        AutomationProperties.GetItemStatus((System.Windows.Controls.TabItem)window.TabControl_Main.Items[(int)section]);

    // Null: the box as it is in a new window. What is not a number of retries means the default.
    [Theory]
    [InlineData(null, 7)]
    [InlineData("0", 0)]
    [InlineData("12", 12)]
    [InlineData("", 7)]
    [InlineData("-5", 7)]
    public void TheRetriesInTheBox_AreAlwaysSentToTheEngine(string? text, int retries)
    {
        WithWindow(window =>
        {
            if (text is not null) window.TextBox_Retry.Text = text;

            // The command that is shown and the options that a download starts with are built apart.
            Assert.Contains($"--download-retry-count {retries}", window.BuildArgsRE("https://example.com/video.mpd"));
            Assert.Contains($"--download-retry-count {retries}", N_m3u8DL_RE_GUI.Core.ArgsBuilder.Build(window.BuildDownloadOptions()));
        });
    }

    [Fact]
    public void FreshWindow_JoinsVideoAndSound_ButKeepsSoundAloneAsItIs()
    {
        WithWindow(window =>
        {
            // The command that is shown and the options that a download starts with are built apart.
            string[] Commands() => [window.BuildArgsRE("https://example.com/video.mpd"), N_m3u8DL_RE_GUI.Core.ArgsBuilder.Build(window.BuildDownloadOptions())];
            Assert.All(Commands(), command => Assert.Contains("--mux-after-done format=mp4:muxer=ffmpeg", command));

            window.CheckBox_AudioOnly.IsChecked = true;
            Assert.All(Commands(), command => Assert.DoesNotContain("--mux-after-done", command));

            window.CheckBox_AudioOnly.IsChecked = false;
            window.CheckBox_SubOnly.IsChecked = true;
            Assert.All(Commands(), command => Assert.DoesNotContain("--mux-after-done", command));
        });
    }

    [Fact]
    public void FreshWindow_ShowsNoChanges()
    {
        WithWindow(window =>
        {
            Assert.Equal(string.Empty, window.TextBlock_OptionsTotalChanged.Text);
            foreach (OptionSection section in Enum.GetValues<OptionSection>())
            {
                var rowCount = Assert.IsType<System.Windows.Controls.TextBlock>(
                    window.FindName($"TextBlock_OptionChanged_{section}"));
                Assert.Equal(string.Empty, rowCount.Text);

                if (section != OptionSection.Cloudflare)
                {
                    var tabCount = Assert.IsType<System.Windows.Controls.TextBlock>(
                        window.FindName($"TextBlock_TabChanged_{section}"));
                    Assert.Equal(string.Empty, tabCount.Text);
                }
            }
        });
    }

    [Fact]
    public void EditingAnOption_UpdatesItsSectionCount()
    {
        WithWindow(window =>
        {
            var defaultMax = window.TextBox_Max.Text;

            window.TextBox_Max.Text = "16";

            Assert.Equal("1 changed", window.TextBlock_OptionChanged_Network.Text);
            Assert.Equal("1 changed", window.TextBlock_TabChanged_Network.Text);
            Assert.Equal("1 changed", window.TextBlock_OptionsTotalChanged.Text);
            Assert.Equal("Changed", AutomationProperties.GetItemStatus(window.TextBox_Max));
            // Screen readers hear the count on the row and on the tab, not only on the field.
            Assert.Equal("1 changed", AutomationProperties.GetItemStatus(window.Button_OptionSection_Network));
            Assert.Equal("1 changed", TabStatus(window, OptionSection.Network));

            window.TextBox_Max.Text = defaultMax;

            Assert.Equal(string.Empty, window.TextBlock_OptionChanged_Network.Text);
            Assert.Equal(string.Empty, window.TextBlock_TabChanged_Network.Text);
            Assert.Equal(string.Empty, window.TextBlock_OptionsTotalChanged.Text);
            Assert.True(string.IsNullOrEmpty(AutomationProperties.GetItemStatus(window.TextBox_Max)));
            Assert.True(string.IsNullOrEmpty(AutomationProperties.GetItemStatus(window.Button_OptionSection_Network)));
            Assert.True(string.IsNullOrEmpty(TabStatus(window, OptionSection.Network)));
        });
    }

    [Fact]
    public void CloudflareField_CountsInCloudflare_AndInTheNetworkTabThatHoldsIt()
    {
        WithWindow(window =>
        {
            window.TextBox_CFReferer.Text = "https://example.com/";

            Assert.Equal("1 changed", window.TextBlock_OptionChanged_Cloudflare.Text);
            Assert.Equal(string.Empty, window.TextBlock_OptionChanged_Network.Text);
            // The Cloudflare group sits inside the Network tab, so that tab's header counts it.
            Assert.Equal("1 changed", window.TextBlock_TabChanged_Network.Text);
            Assert.Equal("1 changed", TabStatus(window, OptionSection.Network));
            Assert.Equal("1 changed", window.TextBlock_OptionsTotalChanged.Text);
        });
    }

    [Fact]
    public void HostedField_KeepsItsSection()
    {
        WithWindow(window =>
        {
            window.CheckBox_BypassCF.IsChecked = true;
            Assert.Same(window.TextBox_Max, window.Host_Threads_Hero.Content);

            window.TextBox_Max.Text = "16";

            Assert.Equal("1 changed", window.TextBlock_OptionChanged_Network.Text);
            Assert.Equal("1 changed", window.TextBlock_OptionChanged_Cloudflare.Text);
            Assert.Equal("2 changed", window.TextBlock_TabChanged_Network.Text);
            Assert.Equal("2 changed", window.TextBlock_OptionsTotalChanged.Text);
        });
    }

    /// <summary>
    /// A browser click that opens the closed app activates the window before it is loaded. A capture
    /// taken then lost its link to the settings and the clipboard, which are read on load.
    /// </summary>
    [Fact]
    public void CaptureWaiting_IsNotTaken_BeforeTheWindowLoaded()
    {
        var folder = Directory.CreateTempSubdirectory("nre-inbox-").FullName;
        try
        {
            WithWindow(window =>
            {
                var inbox = new N_m3u8DL_RE_GUI.Core.NativeBridge.CaptureInbox(folder);
                inbox.Write("curl 'https://example.com/v.m3u8'");
                const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(MainWindow).GetField("_captureInbox", hidden)!.SetValue(window, inbox);

                typeof(MainWindow).GetMethod("OnActivated", hidden)!.Invoke(window, new object[] { EventArgs.Empty });

                Assert.True(inbox.HasPending());
                Assert.Equal(string.Empty, window.TextBox_URL.Text);
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CaptureAfterTheDefaults_CountsItsHeaders()
    {
        WithWindow(window =>
        {
            var applied = window.ApplyCapturePayload("curl 'https://example.com/v.m3u8' -H 'Referer: https://example.com/'");

            Assert.True(applied);
            Assert.NotEqual(string.Empty, window.TextBox_Headers.Text);
            // TextBox_Headers is the only Network field a capture writes.
            Assert.Equal("1 changed", window.TextBlock_OptionChanged_Network.Text);
            Assert.Equal("Changed", AutomationProperties.GetItemStatus(window.TextBox_Headers));
        });
    }

    [Fact]
    public void SwitchingLanguage_RendersCountsInTheNewLanguage()
    {
        WithWindow(window =>
        {
            window.TextBox_Max.Text = "16";

            LanguageService.Default.SetLanguage("zh-CN");

            Assert.Equal("1 项已更改", window.TextBlock_OptionChanged_Network.Text);
            Assert.Equal("1 项已更改", window.TextBlock_TabChanged_Network.Text);
            Assert.Equal("1 项已更改", window.TextBlock_OptionsTotalChanged.Text);
            Assert.Equal("1 项已更改", AutomationProperties.GetItemStatus(window.Button_OptionSection_Network));
            Assert.Equal("已更改", AutomationProperties.GetItemStatus(window.TextBox_Max));
        });
    }

    [Fact]
    public void SectionRows_SummariseTheForm_AndFollowTheLanguage()
    {
        WithWindow(window =>
        {
            Assert.Equal("Off · turns on when Cloudflare is detected", window.TextBlock_OptionSummary_Cloudflare.Text);
            Assert.Equal("Used only for live streams", window.TextBlock_OptionSummary_Live.Text);

            window.TextBox_Max.Text = "16";
            Assert.StartsWith("16 threads", window.TextBlock_OptionSummary_Network.Text);
            Assert.Equal(window.TextBlock_OptionSummary_Network.Text,
                AutomationProperties.GetHelpText(window.Button_OptionSection_Network));

            window.CheckBox_LivePerformAsVod.IsChecked = !window.CheckBox_LivePerformAsVod.IsChecked;
            Assert.Equal("1 live setting set", window.TextBlock_OptionSummary_Live.Text);

            LanguageService.Default.SetLanguage("zh-CN");
            Assert.StartsWith("16 线程", window.TextBlock_OptionSummary_Network.Text);
            Assert.Equal("已设置 1 项直播设置", window.TextBlock_OptionSummary_Live.Text);
        });
    }

    [Fact]
    public void FormSwitches_ShareStateWithOptions()
    {
        WithWindow(window =>
        {
            // ElementName bindings attach once the dispatcher runs; a shown window does this before any click.
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            var start = window.CheckBox_Del.IsChecked == true;

            window.Switch_DelTmp.IsChecked = !start;
            Assert.Equal(!start, window.CheckBox_Del.IsChecked == true);

            window.CheckBox_Del.IsChecked = start;
            Assert.Equal(start, window.Switch_DelTmp.IsChecked == true);

            foreach (var (quick, option) in new[]
            {
                (window.Switch_AutoSelect, window.CheckBox_AutoSelect),
                (window.Switch_Concurrent, window.CheckBox_Concurrent),
                (window.Switch_ParserOnly, window.CheckBox_ParserOnly),
            })
            {
                quick.IsChecked = !(option.IsChecked == true);
                Assert.Equal(quick.IsChecked, option.IsChecked);
            }
        });
    }

    [Fact]
    public void CloudflareMode_QuietsTheFormSwitches()
    {
        WithWindow(window =>
        {
            var switches = new[] { window.Switch_AutoSelect, window.Switch_DelTmp, window.Switch_Concurrent, window.Switch_ParserOnly };

            window.CheckBox_BypassCF.IsChecked = true;
            Assert.All(switches, s => Assert.False(s.IsEnabled));
            Assert.Equal(Visibility.Visible, window.TextBlock_QuickSwitchesCfNote.Visibility);

            window.CheckBox_BypassCF.IsChecked = false;
            Assert.All(switches, s => Assert.True(s.IsEnabled));
            Assert.Equal(Visibility.Collapsed, window.TextBlock_QuickSwitchesCfNote.Visibility);
        });
    }

    [Fact]
    public void HeadersAndLink_ShowTheirHelperLines()
    {
        WithWindow(window =>
        {
            Assert.Equal(Visibility.Collapsed, window.Border_HeadersPreview.Visibility);
            Assert.Equal(Visibility.Collapsed, window.TextBlock_URLHelp.Visibility);

            window.TextBox_Headers.Text = "Referer: https://example.com/\nCookie: a=1; b=2\nAccept: */*";
            window.TextBox_URL.Text = "https://cdn.example.com/v/master.m3u8";

            Assert.Equal(Visibility.Visible, window.Border_HeadersPreview.Visibility);
            Assert.Equal("+ 1 more", window.TextBlock_HeadersMore.Text);
            Assert.Equal("HLS playlist (.m3u8) · 3 headers attached", window.TextBlock_URLHelp.Text);

            // In Cloudflare mode the editable headers box is on the form, so the preview steps aside.
            window.CheckBox_BypassCF.IsChecked = true;
            Assert.Equal(Visibility.Collapsed, window.Border_HeadersPreview.Visibility);
        });
    }

    [Fact]
    public void CaptureSetSaveName_ShowsWhereItCameFrom_UntilEdited()
    {
        WithWindow(window =>
        {
            Assert.Equal(Visibility.Collapsed, window.TextBlock_TitleHelp.Visibility);

            Assert.True(window.ApplyCapturePayload("curl 'https://example.com/v.m3u8'\n# nre-save-name: Lecture 8"));
            Assert.NotEqual(string.Empty, window.TextBox_Title.Text);
            Assert.Equal(Visibility.Visible, window.TextBlock_TitleHelp.Visibility);

            window.TextBox_Title.Text += "-mine";
            Assert.Equal(Visibility.Collapsed, window.TextBlock_TitleHelp.Visibility);
        });
    }

    [Fact]
    public void InvalidFields_AreCountedUnderTheTitle()
    {
        WithWindow(window =>
        {
            Assert.Equal(Visibility.Collapsed, window.TextBlock_FormErrorSummary.Visibility);

            window.TextBox_Proxy.Text = "not a proxy";
            Assert.Equal("Fix 1 thing before this can start.", window.TextBlock_FormErrorSummary.Text);
            // The row of the section that holds the bad field says where to look.
            Assert.Equal("1 field needs a fix", window.TextBlock_OptionSummary_Network.Text);

            window.TextBox_URL.Text = "::bad::";
            Assert.Equal("Fix 2 things before this can start.", window.TextBlock_FormErrorSummary.Text);

            window.TextBox_Proxy.Text = string.Empty;
            window.TextBox_URL.Text = string.Empty;
            Assert.Equal(Visibility.Collapsed, window.TextBlock_FormErrorSummary.Visibility);
            Assert.StartsWith("12 threads", window.TextBlock_OptionSummary_Network.Text);
        });
    }
}
