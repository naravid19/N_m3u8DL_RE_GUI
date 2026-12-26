#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using N_m3u8DL_RE_GUI.Core.Abyss;
using N_m3u8DL_RE_GUI.Core.Capture;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using N_m3u8DL_RE_GUI.Views;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

/// <summary>
/// Draws every page, option tab and dialog in all three languages at sizes from the window's
/// minimum up to a 4K screen. Fails on text that does not fit its box, and on English
/// sentences left in a Chinese page. Set UI_GALLERY_OUT to a folder to also get a PNG of each,
/// in both themes.
/// </summary>
[Collection("LocalizationSharedState")]
public class UiGalleryTests
{
    // Window sizes, frame included, besides the window's minimum: either side of the width where
    // the sidebar becomes a rail, a common laptop, and a 4K screen at 150% and at 100% scaling.
    private static readonly (double W, double H)[] MainSizes = { (1007, 700), (1008, 700), (1280, 800), (2560, 1440), (3840, 2160) };

    public static IEnumerable<object[]> EveryScale => UiRender.Scales.Select(s => new object[] { s });

    private static string[] Themes => UiRender.OutDir != null ? new[] { "Dark", "Light" } : new[] { "Dark" };

    [Theory]
    [MemberData(nameof(EveryScale))]
    public void MainWindow_EveryPageAndOptionTab_HasNoCutOffTextOrHiddenIcon(double scale)
    {
        var problems = new List<string>();
        UiRender.RunInStaKeepingLanguage(() =>
        {
            var probe = new MainWindow();
            var sizes = MainSizes.Prepend((probe.MinWidth, probe.MinHeight)).ToArray();
            probe.Close();

            foreach (var language in UiRender.Languages)
            foreach (var theme in Themes)
            foreach (var (w, h) in sizes)
            {
                LanguageService.Default.SetLanguage(language);
                var window = new MainWindow();
                try
                {
                    UiRender.UseScale(window, scale);
                    UiRender.UseResources(window, theme, language);
                    window.ShowLoadedState();
                    window.ShowStreamBridge(true);
                    foreach (var (name, show) in Surfaces(window))
                    {
                        show();
                        var root = UiRender.Layout(window, UiRender.ClientWidth(window, w), UiRender.ClientHeight(window, h));
                        var id = $"{language}-{theme}-{w}x{h}{UiRender.ScaleTag(scale)}-{name}";
                        UiRender.Save(window, root, id);
                        problems.AddRange(UiRender.CutOffText(root).Concat(UiRender.HiddenIcons(root)).Select(p => $"{id}: {p}"));
                        if (language != "en-US")
                            problems.AddRange(UiRender.EnglishText(window, root).Select(p => $"{id}: English {p}"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        });
        Assert.True(problems.Count == 0, "Text that does not fit or is not translated, or a hidden icon:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>
    /// On every page a field, its label and its button share one text line, and the field and
    /// the button have the same height. A chosen page or option shows that it is, in both themes.
    /// </summary>
    [Fact]
    public void MainWindow_EveryFormRow_LinesUp_AndEveryShapeReads()
    {
        var problems = new List<string>();
        UiRender.RunInStaKeepingLanguage(() =>
        {
            foreach (var scale in new[] { 1.0, 1.25 })
            foreach (var language in new[] { "en-US", "zh-CN" })
            foreach (var (w, h, theme) in new[] { (800.0, 700.0, "Light"), (900.0, 700.0, "Dark"), (1280.0, 800.0, "Dark") })
            {
                LanguageService.Default.SetLanguage(language);
                var window = new MainWindow();
                try
                {
                    UiRender.UseScale(window, scale);
                    UiRender.UseResources(window, theme, language);
                    window.ShowLoadedState();
                    foreach (var (name, show) in Surfaces(window))
                    {
                        show();
                        var root = UiRender.Layout(window, UiRender.ClientWidth(window, w), UiRender.ClientHeight(window, h));
                        var id = $"rows-{language}-{w}{UiRender.ScaleTag(scale)}-{name}";
                        UiRender.Save(window, root, id);
                        problems.AddRange(UiRender.UnevenRows(root).Concat(UiRender.SystemLook(root)).Concat(UiRender.OddShapes(root)).Select(p => $"{id}: {p}"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        });
        Assert.True(problems.Count == 0, "Rows that do not line up, or odd shapes:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>
    /// A part that starts hidden (an error line, a badge, a banner) is checked by nothing here
    /// until some surface shows it: the job count over the Downloads icon shipped broken that way.
    /// </summary>
    [Fact]
    public void EveryPartThatStartsHidden_IsDrawnSomewhereInTheGallery()
    {
        var never = new List<string>();
        UiRender.RunInStaKeepingLanguage(() =>
        {
            LanguageService.Default.SetLanguage("en-US");
            var window = new MainWindow();
            try
            {
                var hidden = typeof(MainWindow).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .Select(f => f.GetValue(window)).OfType<FrameworkElement>()
                    .Where(e => e.Visibility != Visibility.Visible
                        // They hold the "what to download" choice for saved settings and never show.
                        && e.Name is not ("CheckBox_AudioOnly" or "CheckBox_SubOnly")).ToHashSet();
                Assert.NotEmpty(hidden);
                UiRender.UseResources(window, "Dark", "en-US");
                window.ShowLoadedState();
                window.ShowStreamBridge(true);
                foreach (var (_, show) in Surfaces(window))
                {
                    show();
                    // With the labelled sidebar and with the icon rail: each has parts of its own.
                    foreach (var width in new[] { 1280, 900 })
                    {
                        var root = UiRender.Layout(window, width, 800);
                        hidden.RemoveWhere(e => UiRender.IsDrawn(e, root));
                    }
                }
                never.AddRange(hidden.Select(e => e.Name).OrderBy(n => n));
            }
            finally
            {
                window.Close();
            }
        });
        Assert.True(never.Count == 0, "No surface draws:\n" + string.Join("\n", never));
    }

    private static IEnumerable<(string Name, Action Show)> Surfaces(MainWindow window)
    {
        yield return ("Downloads-FirstRun", () => window.NavigateTo(ShellPage.Downloads));
        // The capture watcher could not start: no Stream Bridge cards, and the help says so.
        yield return ("Downloads-FirstRun-NoBridge", () => window.ShowStreamBridge(false));
        yield return ("Downloads-FirstRun-Checking", () => { window.ShowStreamBridge(true); window.ShowToolCheckRunning(true); });
        yield return ("NewDownload", () => { window.ShowToolCheckRunning(false); window.NavigateTo(ShellPage.NewDownload); window.ShowComposeView(); });
        foreach (OptionSection section in Enum.GetValues(typeof(OptionSection)))
        {
            if (section == OptionSection.Cloudflare)
                continue;   // shown on the Network tab
            var s = section;
            yield return ($"Options-{s}", () => { window.NavigateTo(ShellPage.NewDownload); window.ShowOptionsView(s); });
        }
        yield return ("Settings", () => window.NavigateTo(ShellPage.Settings));
        yield return ("Settings-Checking", () => window.ShowToolCheckRunning(true));
        yield return ("Downloads-ResumeBanner", () =>
        {
            window.ShowToolCheckRunning(false);
            window.NavigateTo(ShellPage.Downloads);
            window.Border_ResumeBanner.Visibility = Visibility.Visible;
        });
        yield return ("DropOverlay", () =>
        {
            window.Border_ResumeBanner.Visibility = Visibility.Collapsed;
            window.Grid_DropOverlay.Visibility = Visibility.Visible;
        });

        var engine = window.TextBox_EXE.Text;
        yield return ("Downloads-EngineMissing", () =>
        {
            window.Grid_DropOverlay.Visibility = Visibility.Collapsed;
            window.TextBox_EXE.Text = @"C:\Missing\N_m3u8DL-RE.exe";
        });
        yield return ("NewDownload-EngineMissing", () => { window.NavigateTo(ShellPage.NewDownload); window.ShowComposeView(); });
        yield return ("NewDownload-Cloudflare", () =>
        {
            window.TextBox_EXE.Text = engine;
            window.CheckBox_BypassCF.IsChecked = true;
        });

        var list = Path.Combine(Path.GetTempPath(), $"gallery_{Guid.NewGuid():N}.txt");
        yield return ("NewDownload-BatchList", () =>
        {
            window.CheckBox_BypassCF.IsChecked = false;
            File.WriteAllLines(list, new[] { "https://example.com/a.m3u8", "https://example.com/b.m3u8", "https://example.com/c.mpd" });
            window.TextBox_URL.Text = list;
        });
        yield return ("Downloads-Jobs", () =>
        {
            window.TextBox_URL.Text = string.Empty;
            File.Delete(list);
            window.NavigateTo(ShellPage.Downloads);
            var rows = (ObservableCollection<JobRowViewModel>)window.ListView_Jobs.ItemsSource;
            foreach (var job in SampleJobs())
                rows.Add(new JobRowViewModel(job));
            window.ListView_Jobs.SelectedIndex = 4;
            window.UpdateSidebarBadge(running: 2, queued: 1);
        });
        yield return ("Downloads-Jobs-Log", () => window.ToggleButton_Log.IsChecked = true);
        // Everything the strip and the sidebar can hold at once.
        yield return ("Downloads-Jobs-Command", () =>
        {
            window.Button_StopAll.Visibility = window.Button_OpenFolder.Visibility = Visibility.Visible;
            window.Button_OutputTabCommand.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateSidebarBadge(running: 3, queued: 118);
            window.ShowUpdate(UpdateStep.Available, "v10.20.30");
        });

        yield return ("NewDownload-Captured", () =>
        {
            window.TryApplyCapturedRequest(new CapturedRequest("https://cdn.example.com/video/master.m3u8",
                Enumerable.Range(1, 12).Select(i => new CapturedHeader($"X-Header-{i}", $"value-{i}")).ToList(),
                CapturedStreamKind.Hls,
                new Dictionary<string, string> { ["save-name"] = "lecture-09-sampling" }));
            window.TextBox_WorkDir.Text = Path.GetTempPath();
            window.Button_Stop.Visibility = Visibility.Visible;
        });
        yield return ("NewDownload-Errors", () =>
        {
            window.TextBox_URL.Text = "not a link";
            window.TextBox_WorkDir.Text = @"C:\bad|folder";
            window.TextBox_LiveCatchup.Text = "nonsense";
            window.CheckBox_BypassCF.IsChecked = true;
            window.ReportFormProblem(LanguageService.Default.GetString("Str_StatusClipboardNoCapture", ""));
        });
        foreach (var s in new[] { OptionSection.Download, OptionSection.Network, OptionSection.Security, OptionSection.Media, OptionSection.Live, OptionSection.Advanced })
            yield return ($"Options-{s}-Changed", () =>
            {
                window.ShowOptionsView(s);
                // A value of its own in every plain field and switch, so each tab counts its changes.
                var tab = (DependencyObject)window.TabControl_Main.Items[(int)s];
                foreach (var box in Logical<CheckBox>(tab).Where(b => b.Name is not ("CheckBox_AudioOnly" or "CheckBox_SubOnly" or "CheckBox_BypassCF")))
                    box.IsChecked = box.IsChecked != true;
            });
        yield return ("Settings-Errors", () =>
        {
            window.NavigateTo(ShellPage.Settings);
            window.TextBox_EXE.Text = @"C:\Missing\N_m3u8DL-RE.exe";
            window.TextBox_FFmpegPath.Text = @"C:\Missing\ffmpeg.exe";
            window.ShowUpdateFailure(UpdateFailure.Folder); // the longest text and button of the row
            window.SetLocalizedText(window.TextBlock_NReStatus, "Str_UpdateCheckFailed", "");
            (window.Path_ThemeMoon.Visibility, window.Path_ThemeSun.Visibility) = (window.Path_ThemeSun.Visibility, window.Path_ThemeMoon.Visibility);
        });
        yield return ("Settings-UpdateReady", () => window.ShowUpdate(UpdateStep.Ready, "v10.20.30"));
    }

    private static IEnumerable<T> Logical<T>(DependencyObject node) where T : DependencyObject =>
        LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()
            .SelectMany(c => (c is T match ? new[] { match } : Array.Empty<T>()).Concat(Logical<T>(c)));

    // One job in each state a row can show, with names as long as real ones get.
    private static IEnumerable<DownloadJob> SampleJobs()
    {
        static DownloadJob Job(string name, JobState state, string? saveDir = null)
        {
            var job = new DownloadJob(name, JobKind.Engine, name,
                (_, _) => System.Threading.Tasks.Task.FromResult(JobOutcome.Succeeded), saveDir);
            job.SetState(state);
            return job;
        }

        var running = Job("conference-keynote-2026-full-session-1080p", JobState.Running);
        running.ReportProgress(new DownloadProgress(60, "505.17MB", "846.18MB", "4.51MBps", "00:00:58"));
        yield return running;
        yield return Job("webinar-recording", JobState.Running);   // no progress yet: "Connecting"
        yield return Job("lecture-09-sampling", JobState.Queued);
        yield return Job("product-demo", JobState.Stopping);
        var failed = Job("live-stream-recording", JobState.Failed);
        failed.AppendLog("07:07:43.000 ERROR: Connection refused (10/10)");
        yield return failed;
        yield return Job("trailer", JobState.Succeeded, @"C:\Downloads");
        yield return Job("podcast-episode-12", JobState.Cancelled);
    }

    [Fact]
    public void EveryDialog_HasNoCutOffText_AndEvenRows()
    {
        var problems = new List<string>();
        UiRender.RunInStaKeepingLanguage(() =>
        {
            foreach (var scale in UiRender.Scales)
            foreach (var language in UiRender.Languages)
            foreach (var theme in Themes)
            {
                LanguageService.Default.SetLanguage(language);
                foreach (var (name, create) in Dialogs())
                {
                    var window = create();
                    try
                    {
                        UiRender.UseScale(window, scale);
                        UiRender.UseResources(window, theme, language);
                        var height = window.SizeToContent == SizeToContent.Height ? double.NaN : window.Height;
                        foreach (var width in new[] { window.Width, double.IsNaN(window.MinWidth) || window.MinWidth <= 0 ? window.Width : window.MinWidth }.Distinct())
                        {
                            var root = UiRender.Layout(window, UiRender.ClientWidth(window, width), height);
                            var id = $"{language}-{theme}-{name}-{width}{UiRender.ScaleTag(scale)}";
                            UiRender.Save(window, root, id);
                            problems.AddRange(UiRender.CutOffText(root).Select(p => $"{id}: {p}"));
                            problems.AddRange(UiRender.UnevenRows(root).Concat(UiRender.SystemLook(root)).Select(p => $"{id}: {p}"));
                            if (language != "en-US")
                                problems.AddRange(UiRender.EnglishText(window, root).Select(p => $"{id}: English {p}"));
                        }
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
        });
        Assert.True(problems.Count == 0, "Text that does not fit or is not translated, or rows that do not line up:\n" + string.Join("\n", problems.Distinct()));
    }

    private static IEnumerable<(string Name, Func<Window> Create)> Dialogs()
    {
        yield return ("AbyssQuality", () => new AbyssQualityWindow(AbyssSourceChoice.Ranked(new[]
        {
            new AbyssSource { Label = "720p", Size = 200_000_000, Codec = "h264" },
            new AbyssSource { Label = "1080p", Size = 400_000_000, Codec = "h264" },
        })));
        yield return ("StreamPicker", () => new StreamPickerWindow(new List<CapturedRequest>
        {
            new("https://cdn.example.com/video/master.m3u8", new List<CapturedHeader>(), CapturedStreamKind.Hls),
            new("https://cdn.example.com/video/manifest.mpd", new List<CapturedHeader>(), CapturedStreamKind.Dash),
        }));
        yield return ("CloseConfirmation", () => new CloseConfirmationWindow(new CloseConfirmationViewModel(new[]
        {
            new CloseConfirmationJobItem("lecture-09-sampling", "Running"),
            new CloseConfirmationJobItem("conference-keynote", "Queued"),
        })));
        yield return ("DiscardConfirmation", () => new DiscardConfirmationWindow(
            new DiscardConfirmationViewModel("lecture-09-sampling", "212 MB", @"C:\Downloads\lecture-09-sampling")));
        static EngineDoctorWindow ToolCheck() => new(new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorReport(
            "N_m3u8DL-RE 0.6.0", "Windows", "X64", "X64", ".NET 9", false,
            "en-US", "en-US", @"C:\Tools\N_m3u8DL-RE.exe", @"C:\Tools", null, false, false,
            new[]
            {
                new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorTool("ffmpeg", true, false, @"C:\Tools\ffmpeg.exe", "ok", "7.0", 0, null),
                new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorTool("mp4decrypt", false, false, null, "missing", null, null, null),
            }));
        yield return ("ToolCheck", ToolCheck);
        static EngineDoctorWindow TimedOut() => new(
            new N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorResult(N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorStatus.Timeout));
        yield return ("ToolCheck-Timeout", TimedOut);
        // Try again is shown after a failed check; while the new check runs it says "Checking...".
        yield return ("ToolCheck-Timeout-Checking", () => { var w = TimedOut(); w.ShowChecking(true); return w; });
    }
}
