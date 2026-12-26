#nullable enable
using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Threading;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class NewDownloadModesTests
{
    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex) when (NoteFailure(ex))
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
        {
            throw new AggregateException(error);
        }
    }

    [Fact]
    public void CloudflareMode_CheckedShowsScopeNoteAndHostsHeadersAndThreadsInEssentials()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // By default (unchecked), scope note is collapsed and controls are in Network tab
                Assert.Equal(Visibility.Collapsed, window.Border_CfHeroScopeWarning.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Border_CfScopeWarning.Visibility);
                Assert.Same(window.TextBox_Headers, window.Host_Headers_Network.Content);
                Assert.Null(window.Host_Headers_Hero.Content);
                Assert.Same(window.TextBox_Max, window.Host_Threads_Network.Content);
                Assert.Null(window.Host_Threads_Hero.Content);

                // Check Cloudflare bypass
                window.CheckBox_BypassCF.IsChecked = true;

                // Scope note visible on hero essentials area and in Network tab
                Assert.Equal(Visibility.Visible, window.Border_CfHeroScopeWarning.Visibility);
                Assert.Equal(Visibility.Visible, window.Border_CfScopeWarning.Visibility);
                Assert.Equal(Visibility.Visible, window.Panel_CfHeroFields.Visibility);

                // Controls moved to essentials area
                Assert.Same(window.TextBox_Headers, window.Host_Headers_Hero.Content);
                Assert.Null(window.Host_Headers_Network.Content);
                Assert.Same(window.TextBox_Max, window.Host_Threads_Hero.Content);
                Assert.Null(window.Host_Threads_Network.Content);
                Assert.NotEqual(Visibility.Collapsed, window.TextBox_Headers.Visibility);
                Assert.NotEqual(Visibility.Collapsed, window.TextBox_Max.Visibility);

                // The Network tab keeps no caption without its field
                Assert.Equal(Visibility.Collapsed, window.Label_Headers_Network.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Panel_Threads_Network.Visibility);
                var limits = (Grid)window.Panel_Threads_Network.Parent;
                N_m3u8DL_RE_GUI.Views.Reflow.Apply(limits, 800);
                Assert.Equal(0, Grid.GetColumn((UIElement)window.TextBox_Retry.Parent));

                // Uncheck Cloudflare bypass
                window.CheckBox_BypassCF.IsChecked = false;

                // Scope note collapsed
                Assert.Equal(Visibility.Collapsed, window.Border_CfHeroScopeWarning.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Border_CfScopeWarning.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Panel_CfHeroFields.Visibility);

                // Controls and captions restored to Network tab
                Assert.Equal(Visibility.Visible, window.Label_Headers_Network.Visibility);
                Assert.Equal(Visibility.Visible, window.Panel_Threads_Network.Visibility);
                Assert.Null(window.Host_Headers_Hero.Content);
                Assert.Same(window.TextBox_Headers, window.Host_Headers_Network.Content);
                Assert.Null(window.Host_Threads_Hero.Content);
                Assert.Same(window.TextBox_Max, window.Host_Threads_Network.Content);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Theory]
    [InlineData("en-US", "headers", "proxy is not")]
    [InlineData("zh-CN", "请求标头", "代理不生效")]
    [InlineData("zh-TW", "請求標頭", "代理不生效")]
    public void CloudflareScopeNote_SaysWhatIsSentAndThatTheProxyIsNot(string culture, string sentPart, string proxyPart)
    {
        try
        {
            LanguageService.Default.SetLanguage(culture);
            var note = LanguageService.Default.GetString("Str_CfScopeWarning");
            Assert.Contains(sentPart, note);
            Assert.Contains(proxyPart, note);
        }
        finally
        {
            LanguageService.Default.SetLanguage("en-US");
        }
    }

    [Fact]
    public void EngineMissingReason_FollowsTheLanguage()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                window.TextBox_EXE.Text = @"C:\nonexistent_path\N_m3u8DL-RE.exe";
                Assert.Contains("was not found", window.TextBlock_EngineMissingReason.Text);

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.Contains("未找到", window.TextBlock_EngineMissingReason.Text);

                LanguageService.Default.SetLanguage("zh-TW");
                Assert.Contains("未找到", window.TextBlock_EngineMissingReason.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void BatchInput_ShowsBatchListRunSummaryLineWithCount()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            string? tempFile = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // Create a temporary batch file with 3 stream links
                tempFile = Path.Combine(Path.GetTempPath(), $"batch_{Guid.NewGuid():N}.txt");
                File.WriteAllLines(tempFile, new[]
                {
                    "https://example.com/stream1.m3u8",
                    "https://example.com/stream2.m3u8",
                    "https://example.com/stream3.mpd"
                });

                // Batch service identifies the file as batch input
                var batchService = new BatchScriptService();
                Assert.True(batchService.IsBatchInput(tempFile));

                // Set batch file in URL box
                window.TextBox_URL.Text = tempFile;

                // List-run line shows and displays correct count
                Assert.Equal(Visibility.Visible, window.TextBlock_ImportSummary.Visibility);
                Assert.Equal(ImportSummaryFormatter.FormatBatchImport(3), window.TextBlock_ImportSummary.Text);
                Assert.Contains("3", window.TextBlock_ImportSummary.Text);

                // Switching back to a regular single link clears the summary line
                window.TextBox_URL.Text = "https://example.com/single.m3u8";
                Assert.Equal(Visibility.Collapsed, window.TextBlock_ImportSummary.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_ImportSummary.Text);
            }
            finally
            {
                CloseForGood(window);
                if (tempFile != null && File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void EngineMissing_DisablesButtonGO_BindsHelpText_AndPreventsStartShortcut()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // 1. Verify AutomationProperties.HelpText binding on Button_GO
                var helpTextBinding = BindingOperations.GetBinding(window.Button_GO, AutomationProperties.HelpTextProperty);
                Assert.NotNull(helpTextBinding);
                Assert.Equal("TextBlock_EngineMissingReason", helpTextBinding.ElementName);
                Assert.Equal("Text", helpTextBinding.Path.Path);

                // 2. Set non-existent engine path with Cloudflare bypass OFF
                window.CheckBox_BypassCF.IsChecked = false;
                window.TextBox_EXE.Text = @"C:\nonexistent_path\N_m3u8DL-RE.exe";

                // Button_GO should be disabled
                Assert.False(window.Button_GO.IsEnabled);

                // Reason panel, text, and fix button visible beside Start
                Assert.Equal(Visibility.Visible, window.Panel_EngineMissing.Visibility);
                Assert.Equal(Visibility.Visible, window.Button_FixEngineMissing.Visibility);
                Assert.Contains("N_m3u8DL-RE.exe was not found", window.TextBlock_EngineMissingReason.Text);

                // Alt+S routed command must not be able to execute, and direct click event must not start
                var canExecute = MainWindow.StartDownloadRoutedCommand.CanExecute(null, window.Button_GO);
                Assert.False(canExecute);

                window.Button_GO.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Empty(window.ListView_Jobs.Items);

                // Clicking Button_FixEngineMissing navigates to Settings
                window.Button_FixEngineMissing.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(ShellPage.Settings, window.CurrentPage);

                // 3. Cloudflare mode does NOT need the engine -> re-enables Start
                window.NavigateTo(ShellPage.NewDownload);
                window.CheckBox_BypassCF.IsChecked = true;
                Assert.True(window.Button_GO.IsEnabled);
                Assert.Equal(Visibility.Collapsed, window.Panel_EngineMissing.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_EngineMissingReason.Text);

                // 4. Valid engine path enables Start even when Cloudflare mode is off
                window.CheckBox_BypassCF.IsChecked = false;
                Assert.False(window.Button_GO.IsEnabled);
                Assert.False(MainWindow.StartDownloadRoutedCommand.CanExecute(null, window.Button_GO));

                var cmdPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "cmd.exe");
                window.TextBox_EXE.Text = cmdPath;
                Assert.True(window.Button_GO.IsEnabled);
                Assert.True(MainWindow.StartDownloadRoutedCommand.CanExecute(null, window.Button_GO));
                Assert.Equal(Visibility.Collapsed, window.Panel_EngineMissing.Visibility);
                Assert.Equal(string.Empty, window.TextBlock_EngineMissingReason.Text);

                // 5. Language change refreshes missing engine reason
                window.TextBox_EXE.Text = @"C:\nonexistent_path\N_m3u8DL-RE.exe";
                Assert.False(window.Button_GO.IsEnabled);
                Assert.Contains("was not found", window.TextBlock_EngineMissingReason.Text);

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.Contains("未找到", window.TextBlock_EngineMissingReason.Text);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }
}
