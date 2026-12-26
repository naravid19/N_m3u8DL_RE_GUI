#nullable enable
using N_m3u8DL_RE_GUI.Tests.Fixtures;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace N_m3u8DL_RE_GUI.Tests.Unit.Services;

/// <summary>
/// Guards on MainWindow paths that need a live window to run; see <see cref="ProjectSource"/>.
/// </summary>
public class MainWindowGuardTests
{
    [Theory]
    [InlineData("string BuildArgsRE(")]
    [InlineData("internal DownloadOptions BuildDownloadOptions(")]
    public void TheReSaveNameIsSanitizedLikeTheAbyssAndCfNames(string builder)
    {
        // The title can arrive from the browser's nre-save-name directive with only a
        // Trim(), so the raw text would put "..\" or <>:"|?* straight into --save-name.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", builder);

        Assert.Contains("GetValidFileName(TextBox_Title.Text)", body);
        Assert.DoesNotContain("saveName = TextBox_Title.Text", body);
    }

    [Fact]
    public void ACaptureResetsEveryStreamScopedField_ButNotTheUsersProxy()
    {
        // The Key, the Cloudflare bypass and the TLS profile belong to one Stream. A
        // capture starts its download at once, so a leftover from the previous capture
        // would run the next Stream through the wrong engine or with the wrong key.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "internal bool TryApplyCapturedRequest(");

        Assert.Contains("TextBox_Key.Text = string.Empty;", body);
        Assert.Contains("SelectCfImpersonate(plan.CfImpersonate);", body);
        // A capture without a fingerprint falls back to the first one, not the previous capture's.
        Assert.Contains("Combo_CFImpersonate.SelectedIndex = 0;",
            ProjectSource.MethodBody("MainWindow.xaml.cs", "private void SelectCfImpersonate("));
        Assert.Contains("CheckBox_BypassCF.IsChecked = plan.EnableCfBypass;", body);
        Assert.DoesNotContain("TextBox_Proxy", body);
    }

    [Fact]
    public void ACaptureSetsDeleteAfterDoneOnlyWhenTheExtensionSentIt()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "internal bool TryApplyCapturedRequest(");

        Assert.Contains("plan.DelAfterDone is bool delAfterDone", body);
        Assert.Contains("CheckBox_Del.IsChecked = delAfterDone;", body);
    }

    [Fact]
    public void REOnlyTalksToTheLoopbackProxy_SoNoOtherProxyIsInsertedInFrontOfIt()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async System.Threading.Tasks.Task<bool> RunCfProxyThenReAsync(");

        Assert.Contains("reOptions.Proxy = string.Empty;", body);
        Assert.Contains("reOptions.UseSystemProxy = false;", body);
    }

    [Fact]
    public void ADirectEngineRefusalHandsOverToTheProxyEngineUnlessDirectWasPinned()
    {
        // Exit 6 is m3u8_cf_bypass.py saying the manifest needs RE (init segment,
        // separate rendition, byte ranges). A pinned "direct" engine is reported, not overridden.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> StartCloudflareDownloadAsync(");

        Assert.Contains("cfExitCode == 6", body);
        Assert.Contains("cfOptions with { Serve = true }", body);
        Assert.Contains("pinnedTag == \"direct\"", body);
    }

    [Fact]
    public void ALateTitleFetchNeverOverwritesTheTitleOfACaptureAppliedMeanwhile()
    {
        // Cold start: Window_Loaded awaits the title of the clipboard URL while the inbox
        // drain applies a browser capture and queues its download. The late fetch used to
        // replace nre-save-name after the download had already started under it.
        var fetch = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task PopulateTitleForInputAsync(");
        var apply = ProjectSource.MethodBody("MainWindow.xaml.cs", "internal bool TryApplyCapturedRequest(");

        Assert.Contains("var generation = _captureGeneration;", fetch);
        Assert.Contains("generation == _captureGeneration", fetch);
        Assert.Contains("_captureGeneration++;", apply);
    }

    [Fact]
    public void AnUnattendedCaptureRunNeverOpensTheAbyssQualityDialog()
    {
        // Nobody is at the keyboard when the inbox starts a capture. The flag is set by the
        // drain, consumed before the first await of Button_GO_Click, and only a run without it
        // may show the picker.
        var drain = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void DrainCaptureInbox(");
        var click = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async void Button_GO_Click(");
        var start = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> StartFromFormAsync(");
        var abyss = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> StartAbyssDownloadAsync(");

        Assert.Matches(@"_startingFromCapture = true;\s*Button_GO_Click", drain);
        Assert.True(
            click.IndexOf("_startingFromCapture = false;", System.StringComparison.Ordinal)
                < click.IndexOf("await ", System.StringComparison.Ordinal),
            "the flag must be cleared before the first await");
        Assert.Contains("StartAbyssDownloadAsync(TextBox_URL.Text, unattended)", start);
        Assert.Contains("ranked.Count > 1 && !unattended", abyss);
        Assert.Contains("new Views.AbyssQualityWindow(ranked)", abyss);
    }

    [Fact]
    public void ACaptureIsNotAppliedWhileAnEarlierStartStillReadsTheForm()
    {
        // Abyss, batch and Cloudflare starts read form fields after an await. Applying the next
        // capture in that window handed the earlier job the later capture's title and headers.
        var drain = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void DrainCaptureInbox(");
        var click = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async void Button_GO_Click(");
        var run = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> RunStartAsync(");
        var abyss = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> StartAbyssDownloadAsync(");

        Assert.Contains("_goInFlight > 0", drain);
        Assert.Contains("RunStartAsync(unattended)", click);
        Assert.Contains("_goInFlight++;", run);
        Assert.Contains("_goInFlight--;", run);

        var firstAwait = abyss.IndexOf("await ", System.StringComparison.Ordinal);
        Assert.True(firstAwait > 0);
        var beforeAwait = abyss[..firstAwait];
        Assert.Contains("TextBox_Title.Text", beforeAwait);
        Assert.Contains("TextBox_WorkDir.Text", beforeAwait);
        Assert.DoesNotContain("_lastOutputDirectory", abyss);
        Assert.DoesNotContain("ResetRunState()", abyss);
    }

    [Fact]
    public void JobRowBindingsToReadOnlyPropertiesAreOneWay()
    {
        // ProgressBar.Value binds TwoWay by default, which throws on the read-only
        // JobRowViewModel.Progress as soon as a job row is created.
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");
        var twoWay = System.Text.RegularExpressions.Regex.Match(xaml, @"Value=""\{Binding (?![^}]*Mode=OneWay)[^}]*\}""");

        Assert.False(twoWay.Success, twoWay.Value);
    }

    [Fact]
    public void ACaptureWaitingToStartHoldsTheNextOneInTheInbox()
    {
        // The start is queued on the dispatcher and Button_GO stays enabled until it
        // runs. A second capture drained in that gap overwrote the first one's fields
        // and queued a second start: one capture lost, the other started twice.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void DrainCaptureInbox(");
        var guard = body[..body.IndexOf("while", System.StringComparison.Ordinal)];

        Assert.Contains("_captureStartPending", guard);
        Assert.Matches(@"_captureStartPending = true;\s*Dispatcher\.BeginInvoke", body);
        Assert.Contains("_captureStartPending = false", body);
    }

    [Fact]
    public void StartCloudflareDownloadAsyncPassesCancellationTokenAndHandlesCancellation()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task<Core.Jobs.DownloadJob?> StartCloudflareDownloadAsync(");

        Assert.Contains("runCts.Token", body);
        Assert.Contains("runCts.IsCancellationRequested", body);
        Assert.Contains("SetStatusCancelled()", body);
    }

    [Fact]
    public void StartWatchingCaptureInboxSubscribesToBothCreatedAndRenamed()
    {
        // CaptureInbox.Write writes a .tmp sibling and moves it to .json so readers never see
        // a truncated write. In Windows NTFS, File.Move within the same directory fires Renamed
        // rather than Created on FileSystemWatcher. Listening to both ensures captures are drained
        // immediately while the GUI is already running.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void StartWatchingCaptureInbox(");

        Assert.Contains("_inboxWatcher.Created +=", body);
        Assert.Contains("_inboxWatcher.Renamed +=", body);
    }

    [Fact]
    public void BuildDownloadOptions_MapsCloudflareFieldsFromUi()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "internal DownloadOptions BuildDownloadOptions(");

        Assert.Contains("CfReferer = TextBox_CFReferer?.Text?.Trim()", body);
        Assert.Contains("CfCookie = TextBox_CFCookie?.Text?.Trim()", body);
        Assert.Contains("CfImpersonate", body);
        Assert.Contains("CfKeepSegments = CheckBox_CFKeepSegs?.IsChecked == true", body);
    }

    [Fact]
    public void FlashTextBox_MustReadThemeTokensAndNeverFallBackToAColourLiteral()
    {
        // A literal fallback such as Media.Colors.White painted light-on-white text in dark mode.
        // Contrast of the token pair is asserted in XamlContrastTests.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void FlashTextBox(");

        Assert.DoesNotContain("Colors.White", body);
        Assert.DoesNotContain("FromRgb", body);
        Assert.Contains("FlashSuccessBrush", body);
        Assert.Contains("CardBrush", body);
        // Storyboard.Begin() on a bare brush completed without ever changing its colour (verified
        // in the running app), so the flash must animate the brush directly.
        Assert.Contains("BeginAnimation(Media.SolidColorBrush.ColorProperty", body);
        Assert.DoesNotContain("new Anim.Storyboard", body);
    }

    [Fact]
    public void RefreshValidationState_MustTreatAnEmptyUrlAsNeutral()
    {
        // An untouched field flagged red on launch reads as an error the user has not caused.
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void RefreshValidationState(");

        Assert.Contains("string.IsNullOrWhiteSpace(TextBox_URL.Text)", body);
    }

    [Fact]
    public void HeroRow_MustShareOneHeightAndCommandPreviewMustOwnItsBackgroundInAStyle()
    {
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");
        var code = ProjectSource.ReadFile("MainWindow.xaml.cs");

        Assert.DoesNotContain(" Height=\"32\"", xaml); // leading space: MinHeight="32" on the scroll thumb is unrelated
        Assert.Contains("x:Key=\"CommandBarTextBoxStyle\"", xaml);
        Assert.DoesNotContain("TextBox_Parameter", ProjectSource.MethodBody("MainWindow.xaml.cs", "private void FlashTextBox("));
        Assert.DoesNotContain("ResetTextBoxBackground", code);
    }

    [Fact]
    public void TextBoxChromeTemplate_MustBindTemplatePaddingAndHonorHeroStyle()
    {
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");

        Assert.Contains("x:Key=\"TextBoxChromeTemplate\"", xaml);
        Assert.Contains("Padding=\"{TemplateBinding Padding}\"", xaml);
        Assert.Contains("x:Key=\"HeroTextBoxStyle\"", xaml);
        Assert.Contains("Style=\"{StaticResource HeroTextBoxStyle}\"", xaml);
    }

    [Fact]
    public void StatusStrip_CountsJobs_AndLeavesProgressToTheRows()
    {
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");
        var code = ProjectSource.ReadFile("MainWindow.xaml.cs");

        // A second bar above the list repeated the rows and showed "…" for an unknown percent.
        Assert.DoesNotContain("x:Name=\"ProgressBar_Download\"", xaml);
        Assert.Contains("IsIndeterminate=\"{Binding IsIndeterminate, Mode=OneWay}\"", xaml);
        Assert.Contains("FlashWindowNotification()", code);
    }

    [Fact]
    public void JobSelection_PopulatesFormAndPreservesCommandParameter()
    {
        var selectionChanged = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void ListView_Jobs_SelectionChanged(");
        var populate = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void PopulateFormFromJob(");

        Assert.Contains("PopulateFormFromJob(selected.Job)", selectionChanged);
        Assert.Contains("OnSchedulerChanged()", selectionChanged);
        Assert.Contains("_suspendParameterRefresh = true", populate);
        Assert.Contains("_suspendParameterRefresh = false", populate);
        Assert.Contains("job.Options is DownloadOptions opts", populate);
        Assert.Contains("TextBox_URL.Text = opts.Input ?? string.Empty", populate);
        Assert.Contains("TextBox_Title.Text = opts.SaveName ?? string.Empty", populate);
        Assert.Contains("TextBox_WorkDir.Text = opts.SaveDir ?? string.Empty", populate);
        Assert.Contains("TextBox_Headers.Text = opts.Headers ?? string.Empty", populate);
    }

    [Fact]
    public void JobRow_ResumeButtonConfiguredAndEnqueuesJob()
    {
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");
        var click = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async void Button_JobResume_Click(");
        var resume = ProjectSource.MethodBody("MainWindow.xaml.cs", "private async Task ResumeJob(");

        Assert.Contains("Visibility=\"{Binding ResumeVisibility, Mode=OneWay}\"", xaml);
        Assert.Contains("IsEnabled=\"{Binding CanResume, Mode=OneWay}\"", xaml);
        Assert.Contains("Click=\"Button_JobResume_Click\"", xaml);
        Assert.Contains("Content=\"{DynamicResource Str_Resume}\"", xaml);

        Assert.Contains("await ResumeJob(row)", click);
        Assert.Contains("var oldJob = row.Job;", resume);
        Assert.Contains("oldJob.Options?.Clone() ?? BuildDownloadOptions()", resume);
        Assert.Contains("CreateEngineDownloadJob(options, command)", resume);
        Assert.Contains("EnqueueDownloadJob(newJob)", resume);
    }

    [Fact]
    public void SchedulerStatus_ShowsTheJobCounts()
    {
        var schedulerChanged = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void OnSchedulerChanged(");
        var summary = ProjectSource.MethodBody("MainWindow.xaml.cs", "private void ShowJobsSummary(");

        Assert.Contains("ShowJobsSummary()", schedulerChanged);
        Assert.Contains("JobsSummary.Build(", summary);
    }

    [Fact]
    public void GetComboValue_ComparesPositionNotLocalizedText()
    {
        var body = ProjectSource.MethodBody("MainWindow.xaml.cs", "private static string? GetComboValue(");

        Assert.Contains("SelectedIndex <= 0", body);
        Assert.DoesNotContain("\"(Default)\"", body);
    }
    // A child with no Grid.Row sits in row 0. The Downloads page once shipped with its job list
    // and output viewer both in row 0, so the viewer hid every job row.
    [Theory]
    [InlineData("Page_Downloads")]
    [InlineData("Page_NewDownload")]
    [InlineData("Page_Settings")]
    public void EachDirectChildOfAShellPageHasItsOwnGridRow(string pageName)
    {
        var doc = System.Xml.Linq.XDocument.Parse(ProjectSource.ReadFile("MainWindow.xaml"));
        System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var page = doc.Descendants().Single(e => (string?)e.Attribute(x + "Name") == pageName);

        var rows = page.Elements()
            .Where(e => !e.Name.LocalName.Contains('.'))
            .Select(e => new { e.Name.LocalName, Row = (string?)e.Attribute("Grid.Row") ?? "0" })
            .ToList();

        var shared = rows.GroupBy(r => r.Row).Where(g => g.Count() > 1)
            .Select(g => $"row {g.Key}: {string.Join(", ", g.Select(r => r.LocalName))}").ToList();
        Assert.True(shared.Count == 0, pageName + " has children sharing a row: " + string.Join("; ", shared));
    }

    [Fact]
    public void EveryNamedControlUsedInCodeBehindExistsInMainWindowXaml()
    {
        var xaml = ProjectSource.ReadFile("MainWindow.xaml");
        var cs = ProjectSource.ReadFile("MainWindow.xaml.cs");

        var xamlNames = Regex.Matches(xaml, @"x:Name=""(\w+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet();

        var csMatches = Regex.Matches(
            cs,
            @"\b((?:TextBox|CheckBox|Combo|Button|Border|TextBlock|Panel|ListView|TabControl|Page|Nav|Grid|ToggleButton|Image|RadioButton)_[A-Za-z0-9]+)\b");

        var eventSuffixes = new[]
        {
            "_Click", "_SelectionChanged", "_Checked", "_Unchecked",
            "_MouseLeftButtonDown", "_KeyDown", "_TextChanged",
            "_Drop", "_DragEnter", "_PreviewKeyDown", "_LostFocus"
        };

        var missing = new List<string>();
        foreach (Match match in csMatches)
        {
            var name = match.Groups[1].Value;
            if (eventSuffixes.Any(suffix => name.EndsWith(suffix, System.StringComparison.Ordinal)))
                continue;

            if (!xamlNames.Contains(name) && !missing.Contains(name))
            {
                missing.Add(name);
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void AnUnattendedCaptureStartNeverOpensADialog()
    {
        // The capture file is deleted before the start runs and nobody is at the keyboard,
        // so a dialog would block the queue and lose the capture. The only MessageBox on the
        // start path is ReportStartProblem's manual branch; everything between it and the
        // start methods passes the unattended flag down.
        string Body(string signature) => ProjectSource.MethodBody("MainWindow.xaml.cs", signature);
        var start = Body("private async Task<Core.Jobs.DownloadJob?> StartFromFormAsync(");
        var abyss = Body("private async Task<Core.Jobs.DownloadJob?> StartAbyssDownloadAsync(");
        var cf = Body("private async Task<Core.Jobs.DownloadJob?> StartCloudflareDownloadAsync(");
        var report = Body("private void ReportStartProblem(");

        foreach (var body in new[] { start, abyss, cf,
            Body("private bool EnqueueDownloadJob("),
            Body("private bool CheckAndShowJobConflict("),
            Body("private void ShowJobConflict(") })
        {
            Assert.DoesNotContain("MessageBox.Show(", body);
        }
        Assert.Contains("ReportStartProblem(unattended", Body("private void ShowJobConflict("));

        foreach (var body in new[] { start, abyss, cf })
        {
            foreach (Match call in Regex.Matches(body, @"(EnqueueDownloadJob|CheckAndShowJobConflict)\(([^;]*)\);"))
                Assert.Contains("unattended", call.Groups[2].Value);
        }
        Assert.Contains("StartCloudflareDownloadAsync(unattended)", start);
        Assert.Matches(@"if \(unattended[^)]*\)\s*\{?\s*[^}]*FreeSaveName\(", start);
        Assert.True(
            start.IndexOf("FreeSaveName(", System.StringComparison.Ordinal)
                < start.IndexOf("CheckAndShowJobConflict(", System.StringComparison.Ordinal),
            "the free name must be picked before the conflict check");
        Assert.Contains("ReportStartProblem(unattended", abyss);

        var firstReport = report.IndexOf("if (!unattended)", System.StringComparison.Ordinal);
        Assert.True(firstReport >= 0 && firstReport < report.IndexOf("MessageBox.Show(", System.StringComparison.Ordinal));
        Assert.Single(Regex.Matches(report, @"MessageBox\.Show\("));
    }
}
