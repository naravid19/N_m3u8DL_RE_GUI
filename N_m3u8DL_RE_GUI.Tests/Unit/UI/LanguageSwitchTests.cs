#nullable enable
using N_m3u8DL_RE_GUI.Services;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Text written from code does not follow a DynamicResource. A user who switches language in
/// Settings saw "✓ Latest version" in English until the app restarted.
/// </summary>
[Collection("LocalizationSharedState")]
public class LanguageSwitchTests
{
    [Fact]
    public void UpdateStatusLine_FollowsALanguageSwitch()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                window.ShowLoadedState();
                // What the update check writes when the app is current.
                window.SetLocalizedText(window.TextBlock_UpdateStatus, "Str_UpdateLatest", "✓ Latest version");
                Assert.Equal("✓ Latest version", window.TextBlock_UpdateStatus.Text);

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.Equal("✓ 已是最新版本", window.TextBlock_UpdateStatus.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void StatusBar_ShowsTheJobCountInTheNewLanguage_AfterASwitch()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                window.ShowLoadedState();
                window.SetStatus("Imported batch list", isWarning: true);

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.Equal("就绪", window.TextBlock_Status.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void ImportSummaryOfAPastedCurl_FollowsALanguageSwitch()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                window.ShowLoadedState();
                var data = new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText,
                    "curl 'https://cdn.example.com/v/master.m3u8' -H 'Referer: https://example.com/'");
                window.TextBox_URL.RaiseEvent(new System.Windows.DataObjectPastingEventArgs(data, false, System.Windows.DataFormats.UnicodeText));
                Assert.StartsWith("Imported stream", window.TextBlock_ImportSummary.Text);

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.StartsWith("已导入流", window.TextBlock_ImportSummary.Text);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void StatusBarColour_FollowsATheme_Switch()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            var window = new MainWindow();
            try
            {
                UiRender.UseResources(window, "Dark", "en-US");
                window.SetStatus("Could not read the clipboard", isError: true);

                var merged = window.Resources.MergedDictionaries;
                merged[0] = new System.Windows.ResourceDictionary
                {
                    Source = new System.Uri("pack://application:,,,/N_m3u8DL_RE_GUI;component/Themes/Theme.Light.xaml", System.UriKind.Absolute),
                };
                var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(window.TextBlock_Status.Foreground);
                Assert.Equal("#FFC0392B", brush.Color.ToString());
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void StatusLineClearedSince_StaysClearAfterALanguageSwitch()
    {
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            var dir = System.IO.Directory.CreateTempSubdirectory("relocalize_").FullName;
            try
            {
                window.ShowLoadedState();
                window.TextBox_EXE.Text = @"C:\Missing\N_m3u8DL-RE.exe";
                // A real engine: validation no longer writes the line, only the language switch could.
                var engine = System.IO.Path.Combine(dir, "N_m3u8DL-RE.exe");
                System.IO.File.WriteAllText(engine, "");
                window.TextBox_EXE.Text = engine;
                window.TextBlock_NReStatus.Text = "";

                LanguageService.Default.SetLanguage("zh-CN");
                Assert.Equal("", window.TextBlock_NReStatus.Text);
            }
            finally
            {
                window.Close();
                System.IO.Directory.Delete(dir, true);
            }
        });
    }
}
