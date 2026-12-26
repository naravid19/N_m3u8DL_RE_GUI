#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Core.Jobs;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;
using Xunit;
using static N_m3u8DL_RE_GUI.Tests.Fixtures.TestWindows;

namespace N_m3u8DL_RE_GUI.Tests.Unit.UI;

[Collection("LocalizationSharedState")]
public class FirstRunStartingPointTests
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
    public void EmptyJobList_ShowsStartingPoint_AndHidesWhenJobAdded()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // (b) empty Job List -> starting point visible, JobTable collapsed
                Assert.Equal(Visibility.Visible, window.Grid_FirstRun.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_JobTable.Visibility);
                Assert.NotNull(window.TextBlock_FirstRunTitle);

                // Add a Job row -> starting point hidden, JobTable visible
                var jobRows = (ObservableCollection<JobRowViewModel>)window.ListView_Jobs.ItemsSource;
                var dummyJob = new DownloadJob(
                    "job-1",
                    JobKind.Engine,
                    "Example Stream",
                    (_, _) => System.Threading.Tasks.Task.FromResult(JobOutcome.Succeeded));
                jobRows.Add(new JobRowViewModel(dummyJob));

                Assert.Equal(Visibility.Collapsed, window.Grid_FirstRun.Visibility);
                Assert.Equal(Visibility.Visible, window.Grid_JobTable.Visibility);

                // Remove the Job row -> starting point visible again
                jobRows.Clear();
                Assert.Equal(Visibility.Visible, window.Grid_FirstRun.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_JobTable.Visibility);
            }
            finally
            {
                CloseForGood(window);
            }
        });
    }

    [Fact]
    public void EngineMissing_ShowsMissingNotice_GetAndLocateVisible_AndDisablesNewDownloadOnPage()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // Set a non-existent engine path
                window.TextBox_EXE.Text = @"C:\non_existent_folder_xyz\missing_engine.exe";

                // (c) engine missing -> missing message, Get and Locate visible, New download button on page disabled
                Assert.False(window.Button_NewDownload.IsEnabled, "Top status New download button must be disabled when engine is missing");
                Assert.False(window.Button_EmptyNewDownload.IsEnabled, "Starting point New download button must be disabled when engine is missing");
                Assert.Equal(Visibility.Visible, window.Panel_EmptyEngineMissing.Visibility);
                Assert.False(string.IsNullOrWhiteSpace(window.TextBlock_EmptyEngineMissingReason.Text));
                Assert.Equal(Visibility.Visible, window.Button_EmptyGetEngine.Visibility);
                Assert.Equal(Visibility.Visible, window.Button_EmptyLocateEngine.Visibility);
                Assert.False(window.Button_CheckTools.IsEnabled, "Check tools should be disabled when engine is missing");
                // New download is disabled, so the help line starts with getting the engine.
                Assert.StartsWith("First get N_m3u8DL-RE", window.TextBlock_EmptyDropHelp.Text);

                // Setup rows: N_m3u8DL-RE row says Not found and is red/alarm
                var rows = (IReadOnlyList<ToolCheckRowItem>)window.ItemsControl_SetupRows.ItemsSource;
                var engineRow = rows.First(r => r.Name == "N_m3u8DL-RE");
                Assert.Equal(ToolCheckResultKind.MissingRequired, engineRow.ResultKind);
                Assert.Equal("Not found", engineRow.ResultWord);
                Assert.True(engineRow.IsAlarm);

                // Now set valid engine path (cmd.exe from Windows System directory)
                var validPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                window.TextBox_EXE.Text = validPath;

                Assert.True(window.Button_NewDownload.IsEnabled, "Top status New download button must be enabled when engine is valid");
                Assert.True(window.Button_EmptyNewDownload.IsEnabled, "Starting point New download button must be enabled when engine is valid");
                Assert.Equal(Visibility.Collapsed, window.Panel_EmptyEngineMissing.Visibility);
                Assert.True(window.Button_CheckTools.IsEnabled, "Check tools should be enabled when engine is valid");
                Assert.DoesNotContain("N_m3u8DL-RE", window.TextBlock_EmptyDropHelp.Text);

                rows = (IReadOnlyList<ToolCheckRowItem>)window.ItemsControl_SetupRows.ItemsSource;
                engineRow = rows.First(r => r.Name == "N_m3u8DL-RE");
                Assert.Equal(ToolCheckResultKind.Found, engineRow.ResultKind);
                Assert.Equal("Found", engineRow.ResultWord);
                Assert.False(engineRow.IsAlarm);
            }
            finally
            {
                CloseForGood(window);
            }
        });
    }

    [Fact]
    public void Locate_ApplyEnginePath_UpdatesTextBoxExeConfigAndPageStateWithoutRestart()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                // Initial state: set invalid engine path
                window.ApplyEnginePath(@"C:\non_existent_folder_xyz\missing_engine.exe");
                Assert.False(window.Button_NewDownload.IsEnabled);
                Assert.Equal(Visibility.Visible, window.Panel_EmptyEngineMissing.Visibility);

                // Drive the testable Locate action (ApplyEnginePath) with valid path
                var validPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                window.ApplyEnginePath(validPath);

                // 1. TextBox_EXE is updated
                Assert.Equal(validPath, window.TextBox_EXE.Text);

                // 2. Config service has persisted the path
                var configService = new JsonConfigService();
                var loaded = configService.Load("config.txt");
                var configEnginePath = loaded.GetDecodedBase64("程序路径");
                Assert.Equal(validPath, configEnginePath);

                // 3. Page state re-evaluated without restart
                Assert.True(window.Button_NewDownload.IsEnabled);
                Assert.True(window.Button_EmptyNewDownload.IsEnabled);
                Assert.Equal(Visibility.Collapsed, window.Panel_EmptyEngineMissing.Visibility);

                // 4. Setup rows re-evaluated
                var rows = (IReadOnlyList<ToolCheckRowItem>)window.ItemsControl_SetupRows.ItemsSource;
                var engineRow = rows.First(r => r.Name == "N_m3u8DL-RE");
                Assert.Equal(ToolCheckResultKind.Found, engineRow.ResultKind);
                Assert.Equal("Found", engineRow.ResultWord);

                // 5. Start button on New download is refreshed
                Assert.True(window.Button_GO.IsEnabled);
            }
            finally
            {
                CloseForGood(window);
            }
        });
    }

    [Fact]
    public void ToolCheckResult_IsForgottenWhenTheEnginePathChanges()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
                var engineA = Path.Combine(system, "cmd.exe");
                var engineB = Path.Combine(system, "where.exe");
                window.TextBox_EXE.Text = engineA;

                var result = new EngineDoctorResult(EngineDoctorStatus.Success, new EngineDoctorReport(
                    Application: "N_m3u8DL-RE", Os: "Windows", OsArchitecture: "X64", ProcessArchitecture: "X64",
                    Runtime: ".NET", DynamicCodeSupported: true, Culture: "en-US", UiLanguage: "en-US",
                    Executable: engineA, WorkingDirectory: system, ConfigurationPath: null,
                    ConfigurationEnabled: false, ConfigurationExists: false,
                    Tools: new List<EngineDoctorTool> { new("mkvmerge", false, false, null, "ok", "80.0", 0, null) }));
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(MainWindow).GetField("_lastDoctorResult", flags)!.SetValue(window, result);
                typeof(MainWindow).GetField("_lastDoctorEnginePath", flags)!.SetValue(window, engineA);

                // Same engine: the Tool Check result is shown
                window.ApplyEnginePath(engineA);
                var rows = (IReadOnlyList<ToolCheckRowItem>)window.ItemsControl_SetupRows.ItemsSource;
                Assert.Equal(ToolCheckResultKind.Found, rows.First(r => r.Name == "mkvmerge").ResultKind);

                // Different engine: that result describes another program, so it goes back to not checked
                window.TextBox_EXE.Text = engineB;
                rows = (IReadOnlyList<ToolCheckRowItem>)window.ItemsControl_SetupRows.ItemsSource;
                Assert.Equal(ToolCheckResultKind.NotChecked, rows.First(r => r.Name == "mkvmerge").ResultKind);
            }
            finally
            {
                CloseForGood(window);
                LanguageService.Default.SetLanguage("en-US");
            }
        });
    }

    [Fact]
    public void StartingPointHelpText_DoesNotContainUnimplementedShortcuts()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();

                var helpText = window.TextBlock_EmptyDropHelp.Text;
                Assert.False(string.IsNullOrWhiteSpace(helpText));

                // Assert no shortcuts other than Alt+S, Alt+G, Enter, Escape
                var banned = new[] { "Ctrl+", "Alt+N", "Alt+D", "F5", "Ctrl+V", "Ctrl+C", "Alt+P", "Alt+O" };
                foreach (var b in banned)
                {
                    Assert.DoesNotContain(b, helpText, StringComparison.OrdinalIgnoreCase);
                }

                // Ticket 14: After drop overlay, the window takes drops
                Assert.Contains("window", helpText, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("link box", helpText, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                CloseForGood(window);
            }
        });
    }

    [Fact]
    public void StreamBridgeOff_HidesItsCards_AndTheHelpStopsOfferingBrowserCapture()
    {
        RunInSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            MainWindow? window = null;
            var dir = System.IO.Directory.CreateTempSubdirectory("bridge_").FullName;
            try
            {
                LanguageService.Default.SetLanguage("en-US");
                window = new MainWindow();
                var engine = System.IO.Path.Combine(dir, "N_m3u8DL-RE.exe");
                System.IO.File.WriteAllText(engine, "");
                window.TextBox_EXE.Text = engine;

                window.ShowStreamBridge(true);
                Assert.Equal(Visibility.Visible, window.Border_StreamBridge.Visibility);
                Assert.Contains("browser", window.TextBlock_EmptyDropHelp.Text);

                window.ShowStreamBridge(false);
                Assert.Equal(Visibility.Collapsed, window.Border_StreamBridge.Visibility);
                Assert.Equal(Visibility.Collapsed, window.Grid_SettingsStreamBridge.Visibility);
                Assert.Equal(Visibility.Collapsed, window.TextBlock_SettingsStreamBridgeDesc.Visibility);
                Assert.DoesNotContain("browser", window.TextBlock_EmptyDropHelp.Text);
            }
            finally
            {
                CloseForGood(window);
                System.IO.Directory.Delete(dir, true);
            }
        });
    }
}
