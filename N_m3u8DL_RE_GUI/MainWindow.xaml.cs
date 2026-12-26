#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using MessageBox = System.Windows.MessageBox;
using Path = System.IO.Path;
using TextBox = System.Windows.Controls.TextBox;
using WpfComboBox = System.Windows.Controls.ComboBox;
using Media = System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using Anim = System.Windows.Media.Animation;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Abyss;
using N_m3u8DL_RE_GUI.Core.Capture;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.ViewModels;
using Services = N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI
{
    /// <summary>
    /// MainWindow.xaml interaction logic.
    /// 
    /// Changelog:
    /// 2019-06-17: Refactored UI and fixed iQiyi title extraction bug
    /// 2019-06-18: Added application icon
    /// 2019-06-23: Improved executable search logic, URL regex matching,
    ///             auto-detect URL and title on startup, focus on URL textbox,
    ///             Enter key support for URL/title fields, ALT+S shortcut for GO button
    /// 2019-07-24: Optimized video title extraction, added downloadRange parameter
    /// 2019-08-11: Batch txt supports custom filenames
    /// 2019-08-17: Added iQiyi DASH direct download, fixed Tencent Video title bug
    /// 2019-09-18: Added speed limit, new UI design, control tooltips
    /// 2019-09-28: URL comparison before assignment on double-click
    /// 2019-10-09: Auto-detect file encoding
    /// 2019-10-24: Read iqiyicookie.txt for DASH requests
    /// 2019-12-16: Skip empty lines in batch txt, Tencent Unicode conversion
    /// 2020-02-01: Fixed WeTV title detection issues
    /// 2020-02-17: Auto-name from meta.json, KEY file validation, resizable window
    /// 2020-04-17: Changed BAT encoding to UTF-8
    /// 2020-11-21: UI fixes
    /// 2021-01-24: Multi-language support (CN/TW/EN)
    /// 2021-03-04: Proxy settings, save proxy and headers
    /// 2021-03-21: MPD batch support
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly Services.IUtilityService _utilityService;
        private readonly Services.IConfigService _configService;
        private readonly Services.IBatchScriptService _batchScriptService;
        private readonly Services.IDragDropService _dragDropService;
        private readonly Func<Services.IDownloadService> _downloadServiceFactory;
        // Null: the Abyss fetcher makes its own client. Tests pass one that never answers.
        private System.Net.Http.HttpClient? _abyssHttpClient;
        // Finds a Python with curl_cffi for Cloudflare starts. Tests pass one that answers late.
        private Func<CancellationToken, Task<string?>> _findCurlCffiPython = PythonLocator.FindWithCurlCffiAsync;
        private readonly N_m3u8DL_RE_GUI.Core.Jobs.JobScheduler _jobScheduler = new(maxConcurrent: 2);
        private readonly System.Collections.ObjectModel.ObservableCollection<ViewModels.JobRowViewModel> _jobRows = new();
        private readonly ViewModels.JobOutputViewerViewModel _viewerViewModel = new();
        private readonly ViewModels.MediaModeChoice _mediaModeChoice = new();
        private readonly ViewModels.OptionChangeTracker _optionTracker = new();
        private readonly List<(string Name, ViewModels.OptionSection Section, System.Windows.Controls.Control Control)> _optionControls = new();
        private readonly Dictionary<System.Windows.Controls.Control, (System.Windows.Documents.AdornerLayer Layer, Views.ChangedDotAdorner Adorner)> _changedDotAdorners = new();
        private bool _syncingMediaMode;
        private bool _suspendParameterRefresh = true;
        private bool _isCheckingEngineUpdate;
        private N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorResult? _lastDoctorResult;
        private string? _lastDoctorEnginePath;
        // One token source for whatever long-running operation is currently cancellable.
        // Each operation creates its own, publishes it here for Button_Stop, and clears
        // the field only if it is still the owner. Sharing a single field across the
        // async void handlers previously let one flow dispose another's live token.
        private System.Threading.CancellationTokenSource? _activeOperationCts;
        private ResumeJob? _activeResumeJob;
        // Captured from the XAML so the batch flow can restore the real label (icon and
        // access key included) instead of hard-coding a second, drifting copy of it.
        private object? _downloadButtonLabel;
        // DefaultBorderBrush and ErrorBorderBrush are gone: borders and status colors
        // now come from theme resources at runtime.

        /// <summary>
        /// Creates a token source for a new cancellable operation and publishes it so
        /// Button_Stop can reach it.
        /// </summary>
        private System.Threading.CancellationTokenSource BeginCancellableOperation()
        {
            var cts = new System.Threading.CancellationTokenSource();
            _activeOperationCts = cts;
            return cts;
        }

        /// <summary>Retires a token source, clearing the shared field only if we still own it.</summary>
        private void EndCancellableOperation(System.Threading.CancellationTokenSource cts)
        {
            if (ReferenceEquals(_activeOperationCts, cts))
                _activeOperationCts = null;

            try { cts.Dispose(); } catch (ObjectDisposedException) { }
        }

        /// <summary>Alt+S / Enter — routed to Button_GO_Click, the real download path.</summary>
        public static readonly RoutedUICommand StartDownloadRoutedCommand =
            new("Start Download", nameof(StartDownloadRoutedCommand), typeof(MainWindow));

        /// <summary>Escape — routed to Button_Stop_Click.</summary>
        public static readonly RoutedUICommand StopDownloadRoutedCommand =
            new("Stop Download", nameof(StopDownloadRoutedCommand), typeof(MainWindow));

        public MainWindow()
        {
            InitializeComponent();
            InitializeOptionChangeTracking();
            if (Application.Current is { } app)
                app.SessionEnding += (_, _) => _sessionEnding = true;
            Services.ThemeManager.TrackWindow(this);
            _downloadButtonLabel = Button_GO.Content;

            UpdateAppTitle();
            Services.LanguageService.Default.LanguageChanged += OnLanguageChanged;
            SyncGuiLanguageCombo();
            SyncThemeCombo();

            CommandBindings.Add(new CommandBinding(
                StartDownloadRoutedCommand,
                (_, _) => Button_GO_Click(Button_GO, new RoutedEventArgs()),
                (_, e) => e.CanExecute = IsEnabled && Button_GO.IsEnabled));

            CommandBindings.Add(new CommandBinding(
                StopDownloadRoutedCommand,
                (_, _) => Button_Stop_Click(Button_Stop, new RoutedEventArgs()),
                (_, e) => e.CanExecute = Button_Stop.Visibility == Visibility.Visible && Button_Stop.IsEnabled));

            // Windows activates a window before it is loaded, and Window_Loaded then writes the saved
            // settings and the clipboard link into the form. A capture taken before that lost its link.
            Loaded += (_, _) =>
            {
                StartWatchingCaptureInbox();
                Activated += (_, _) => DrainCaptureInbox();
            };

            TextBox_URL.Focus();
            System.Windows.DataObject.AddPastingHandler(TextBox_URL, TextBox_URL_Pasting);
            var serviceProvider = ViewModels.ViewModelLocator.ServiceProvider;
            _utilityService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IUtilityService>(serviceProvider);
            _configService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IConfigService>(serviceProvider);
            _batchScriptService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IBatchScriptService>(serviceProvider);
            _dragDropService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IDragDropService>(serviceProvider);
            _downloadServiceFactory = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Func<Services.IDownloadService>>(serviceProvider)
                ?? (() => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IDownloadService>(serviceProvider));
            ListView_Jobs.ItemsSource = _jobRows;
            _jobRows.CollectionChanged += (s, e) => UpdateJobListVisibility();
            UpdateJobListVisibility();
            RefreshDropAndBridgeHelp();
            _jobScheduler.Changed += () => Dispatcher.InvokeAsync(OnSchedulerChanged);
            Border_OutputViewer.DataContext = _viewerViewModel;

            _mediaModeChoice.SetAudioOnly(CheckBox_AudioOnly?.IsChecked == true);
            if (CheckBox_SubOnly?.IsChecked == true)
            {
                _mediaModeChoice.SetSubtitlesOnly(true);
            }
            SyncMediaModeUi();
            SyncDependentControlStates();
            RefreshEngineState();
        }

        private void OnSchedulerChanged()
        {
            var jobs = _jobScheduler.Jobs;
            bool hasActive = jobs.Any(j => j.State is Core.Jobs.JobState.Running or Core.Jobs.JobState.Stopping or Core.Jobs.JobState.Queued);
            bool canStopAny = jobs.Any(j => j.State is Core.Jobs.JobState.Running or Core.Jobs.JobState.Queued);
            Button_StopAll.Visibility = hasActive ? Visibility.Visible : Visibility.Collapsed;
            Button_StopAll.IsEnabled = canStopAny;
            Button_Stop.Visibility = hasActive ? Visibility.Visible : Visibility.Collapsed;
            Button_Stop.IsEnabled = ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel sel
                ? sel.CanStop
                : canStopAny;
            if (_jobRows.Count > 0)
            {
                Border_JobList.Visibility = Visibility.Visible;
            }

            int running = jobs.Count(j => j.State == Core.Jobs.JobState.Running);
            int queued = jobs.Count(j => j.State == Core.Jobs.JobState.Queued);
            UpdateSidebarBadge(running, queued);

            ShowJobsSummary();
            Button_OpenFolder.Visibility = ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel selected
                ? selected.OpenFolderVisibility
                : Visibility.Collapsed;
        }

        private void PopulateFormFromJob(Core.Jobs.DownloadJob job)
        {
            // An unreadable capture's row has nothing to show, so the form keeps what was typed.
            if (job == null || job.Resume == Core.Jobs.JobResume.None) return;

            _suspendParameterRefresh = true;
            try
            {
                // The row reruns through the form, where the bypass box, not the link, picks a
                // Cloudflare start. A later capture may have changed the box.
                if (CheckBox_BypassCF != null)
                    CheckBox_BypassCF.IsChecked = job.Kind == Core.Jobs.JobKind.Cloudflare;

                if (job.Options is DownloadOptions opts)
                {
                    TextBox_URL.Text = opts.Input ?? string.Empty;
                    TextBox_Title.Text = opts.SaveName ?? string.Empty;
                    TextBox_WorkDir.Text = opts.SaveDir ?? string.Empty;
                    TextBox_Headers.Text = opts.Headers ?? string.Empty;
                    if (TextBox_Key != null) TextBox_Key.Text = opts.Key ?? string.Empty;
                    if (TextBox_Proxy != null) TextBox_Proxy.Text = opts.Proxy ?? string.Empty;
                    // The box holds a folder the user typed. One made for this job must not go there:
                    // the next download would run inside it, and discarding either job deletes both.
                    if (TextBox_TmpDir != null)
                        TextBox_TmpDir.Text = ResumePaths.IsJobOwnedTmpDir(opts.TmpDir, job.Id) ? string.Empty : opts.TmpDir ?? string.Empty;
                    if (TextBox_Baseurl != null) TextBox_Baseurl.Text = opts.BaseUrl ?? string.Empty;
                    // This row retries from the form, and a later capture may have replaced these.
                    // The retry must take the quality this capture was sent with.
                    if (job.Resume == Core.Jobs.JobResume.FromForm)
                    {
                        // Audio only is sent as these two rules; the box itself still holds the user's text.
                        if (CheckBox_AudioOnly?.IsChecked != true)
                            TextBox_SelectAudio.Text = opts.SelectAudio ?? string.Empty;
                        TextBox_SelectVideo.Text = opts.SelectVideo ?? string.Empty;
                        TextBox_SelectSubtitle.Text = opts.SelectSubtitle ?? string.Empty;
                        CheckBox_Del.IsChecked = opts.DelAfterDone;
                    }
                    // A Cloudflare row retries with its own referer, cookie and fingerprint.
                    if (TextBox_CFReferer != null) TextBox_CFReferer.Text = opts.CfReferer ?? string.Empty;
                    if (TextBox_CFCookie != null) TextBox_CFCookie.Text = opts.CfCookie ?? string.Empty;
                    if (Combo_CFImpersonate != null) SelectCfImpersonate(opts.CfImpersonate);
                }
                else
                {
                    TextBox_URL.Text = job.DisplayName ?? string.Empty;
                    TextBox_Title.Text = job.SaveName ?? string.Empty;
                    TextBox_WorkDir.Text = job.SaveDir ?? string.Empty;
                    TextBox_Headers.Text = string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(job.Command))
                {
                    TextBox_Parameter.Text = job.Command;
                }
                else
                {
                    GetParameter();
                }
            }
            finally
            {
                _suspendParameterRefresh = false;
            }
        }

        /// <summary>Selects the fingerprint whose tag matches, or the first one when none does.</summary>
        private void SelectCfImpersonate(string? tag)
        {
            Combo_CFImpersonate.SelectedIndex = 0;
            if (tag == null) return;
            foreach (var item in Combo_CFImpersonate.Items)
            {
                if (item is ComboBoxItem cbi &&
                    string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                {
                    Combo_CFImpersonate.SelectedItem = cbi;
                    break;
                }
            }
        }

        private void ListView_Jobs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel selected)
            {
                _viewerViewModel.SelectJob(selected.Job);
                Border_OutputViewer.Visibility = Visibility.Visible;
                if (ToggleButton_Log != null) ToggleButton_Log.IsChecked = true;
                UpdateOutputViewerTabVisuals();
                TextBox_Log.ClearLog();
                _shownLogTotal = 0;
                SyncSelectedLog(selected.Job);
                PopulateFormFromJob(selected.Job);
                _lastOutputDirectory = selected.Job.SaveDir;
                OnSchedulerChanged();
            }
            else
            {
                _viewerViewModel.SelectJob(null);
            }
        }

        /// <returns>Whether the job was queued. A start that awaited passes the form it read
        /// before the wait, so a refused capture's Failed row records that form.</returns>
        private bool EnqueueDownloadJob(Core.Jobs.DownloadJob job, bool unattended = false, StartForm? form = null)
        {
            if (_isClosing) return false;

            if (!_jobScheduler.Enqueue(job))
            {
                ShowJobConflict(job.DisplayName, unattended, form);
                return false;
            }

            // A finished job with the same Id was replaced by the scheduler; drop its row too.
            var live = _jobScheduler.Jobs;
            foreach (var stale in _jobRows.Where(r => !live.Contains(r.Job)).ToList())
            {
                stale.Detach();
                _jobRows.Remove(stale);
            }

            var row = new ViewModels.JobRowViewModel(job);
            _jobRows.Add(row);
            ListView_Jobs.SelectedItem = row;
            Border_JobList.Visibility = Visibility.Visible;

            NavigateTo(ShellPage.Downloads);
            return true;
        }

        /// <summary>Log lines of the selected job already in the log box.</summary>
        private int _shownLogTotal;

        /// <summary>
        /// Appends the selected job's log lines the box has not shown yet. Replay on selection and
        /// live lines both go through here, so a line queued before a replay is never added twice.
        /// </summary>
        private void SyncSelectedLog(Core.Jobs.DownloadJob job)
        {
            if (ListView_Jobs.SelectedItem is not ViewModels.JobRowViewModel sel || sel.Id != job.Id)
                return;

            var lines = job.GetLogsSince(_shownLogTotal, out var total);
            foreach (var line in lines)
                AppendLog(line);
            _shownLogTotal = total;
        }

        private IProgress<Core.Jobs.DownloadProgress> CreateJobProgressReporter(Core.Jobs.DownloadJob job) =>
            new Progress<Core.Jobs.DownloadProgress>(p =>
            {
                job.ReportProgress(p);
                Dispatcher.InvokeAsync(OnSchedulerChanged);
            });

        private Action<string> CreateJobLogReporter(Core.Jobs.DownloadJob job) =>
            line =>
            {
                job.AppendLog(line);
                Dispatcher.InvokeAsync(() => SyncSelectedLog(job));
            };

        private bool CheckAndShowJobConflict(string? saveDir, string? saveName, string? tmpDir = null, bool unattended = false, StartForm? form = null)
        {
            var conflict = Core.Jobs.JobConflictChecker.FindConflict(_jobScheduler.Jobs, saveDir, saveName, tmpDir);
            if (conflict == null)
                return false;

            ShowJobConflict(conflict.DisplayName, unattended, form);
            return true;
        }

        private void ShowJobConflict(string jobName, bool unattended = false, StartForm? form = null)
        {
            var msgTemplate = Services.LanguageService.Default.GetString(
                "Str_JobNameConflictMsg",
                "Another active download is already using this save file or temporary folder ({0}).\n\nPlease wait for it to complete or choose a different name.");
            var title = Services.LanguageService.Default.GetString(
                "Str_JobNameConflictTitle",
                "Name already in use");
            // A capture that is already downloading (same link with no save name, same Abyss
            // video) cannot take a new name: it would share the running job's temp folder.
            ReportStartProblem(unattended, string.Format(msgTemplate, jobName), title, MessageBoxImage.Warning, form);
        }

        /// <summary>The kind of job GO starts from the form, in the order StartFromFormAsync picks it.</summary>
        private Core.Jobs.JobKind FormStartKind()
        {
            var url = TextBox_URL.Text;
            return AbyssMetadataFetcher.IsAbyssUrl(url) ? Core.Jobs.JobKind.Abyss
                : _batchScriptService.IsBatchInput(url) ? Core.Jobs.JobKind.Batch
                : CheckBox_BypassCF?.IsChecked == true ? Core.Jobs.JobKind.Cloudflare
                : Core.Jobs.JobKind.Engine;
        }

        /// <summary>The form as a start found it. A start that awaits reads it first, so its Failed
        /// row records what was started even when the form changes during the wait.</summary>
        private sealed record StartForm(string Url, string Title, Core.Jobs.JobKind Kind, DownloadOptions Options, string? Command);

        private StartForm ReadStartForm()
        {
            var kind = FormStartKind();
            return new StartForm(TextBox_URL.Text, TextBox_Title.Text, kind, BuildDownloadOptions(),
                // Selecting the row shows the engine arguments the capture would have run.
                kind == Core.Jobs.JobKind.Engine ? BuildArgsRE() : null);
        }

        /// <summary>
        /// Shows a start problem, or for a browser capture, which has nobody at the keyboard and
        /// whose capture file is already gone, puts it on a Failed job row so it is not lost.
        /// </summary>
        private void ReportStartProblem(bool unattended, string message, string title, MessageBoxImage icon, StartForm? form = null)
        {
            if (!unattended)
            {
                MessageBox.Show(message, title, MessageBoxButton.OK, icon);
                return;
            }

            form ??= ReadStartForm();
            var job = FailedCaptureRow("capture-failed-", form.Kind,
                string.IsNullOrWhiteSpace(form.Title) ? form.Url : form.Title, title, message);
            // Selecting the row loads it into the form, so it must carry the form it came from.
            job.Options = form.Options;
            job.Command = form.Command;
            job.Resume = Core.Jobs.JobResume.FromForm;
            EnqueueDownloadJob(job);
        }

        private static Core.Jobs.DownloadJob FailedCaptureRow(string idPrefix, Core.Jobs.JobKind kind, string name, string title, string message)
        {
            var reason = Regex.Replace(message, @"\s+", " ").Trim();
            var job = new Core.Jobs.DownloadJob(
                $"{idPrefix}{Guid.NewGuid():N}",
                kind,
                name,
                (_, _) => Task.FromResult(Core.Jobs.JobOutcome.Failed));
            job.AppendLog($"{DateTime.Now:HH:mm:ss.fff} ERROR: {title}: {reason}");
            job.SetStatus(reason);
            // Failed before it is queued, so the scheduler never holds it behind busy slots.
            job.SetState(Core.Jobs.JobState.Failed);
            return job;
        }

        private void TextBox_MaxConcurrentJobs_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (TextBox_MaxConcurrentJobs == null) return;
            if (int.TryParse(TextBox_MaxConcurrentJobs.Text?.Trim(), out var val))
                _jobScheduler.MaxConcurrent = val;
            RefreshConcurrencyLimitHelp();
        }

        // Explains a typed value the queue will clamp; the box itself is rewritten on LostFocus.
        private void RefreshConcurrencyLimitHelp()
        {
            if (int.TryParse(TextBox_MaxConcurrentJobs?.Text?.Trim(), out var val))
            {
                var clamped = Core.Jobs.JobScheduler.ClampConcurrencyLimit(val);
                UpdateConcurrencyLimitHelp(val != clamped ? (val, clamped) : null);
            }
            else
            {
                UpdateConcurrencyLimitHelp(null);
            }
        }

        private void TextBox_MaxConcurrentJobs_LostFocus(object sender, RoutedEventArgs e)
        {
            if (TextBox_MaxConcurrentJobs == null) return;
            var clamped = Services.MainWindowConfigMapper.ResolveMaxConcurrentJobs(TextBox_MaxConcurrentJobs.Text);
            _jobScheduler.MaxConcurrent = clamped;
            ShowConcurrencyLimit();
            UpdateConcurrencyLimitHelp(null);
        }

        private void UpdateConcurrencyLimitHelp((int typed, int clamped)? clampInfo)
        {
            if (TextBlock_MaxConcurrentJobsHelp == null) return;

            if (TextBox_MaxConcurrentJobs != null)
            {
                TextBox_MaxConcurrentJobs.Tag = clampInfo.HasValue ? "warn" : null;
            }

            if (clampInfo.HasValue)
            {
                var template = Services.LanguageService.Default.GetString(
                    "Str_MaxConcurrentJobsClamped",
                    "{0} counts as {1}. The queue never runs more than 8 at once.");
                var msg = string.Format(template, clampInfo.Value.typed, clampInfo.Value.clamped);
                TextBlock_MaxConcurrentJobsHelp.Text = msg;
                TextBlock_MaxConcurrentJobsHelp.SetResourceReference(TextBlock.ForegroundProperty, "WarnBrush");
            }
            else
            {
                var msg = Services.LanguageService.Default.GetString(
                    "Str_MaxConcurrentJobsHelp",
                    "1 to 8. Extra downloads wait in the queue.");
                TextBlock_MaxConcurrentJobsHelp.Text = msg;
                TextBlock_MaxConcurrentJobsHelp.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
        }

        private void ShowConcurrencyLimit()
        {
            if (TextBox_MaxConcurrentJobs == null) return;
            TextBox_MaxConcurrentJobs.Text = _jobScheduler.MaxConcurrent.ToString();
            TextBox_MaxConcurrentJobs.CaretIndex = TextBox_MaxConcurrentJobs.Text.Length;
        }

        private void Button_StopAll_Click(object sender, RoutedEventArgs e)
        {
            _jobScheduler.StopAll();
        }

        private void Button_JobStop_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ViewModels.JobRowViewModel row)
            {
                _jobScheduler.Stop(row.Id);
            }
        }

        private async void Button_JobResume_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ViewModels.JobRowViewModel row && row.CanResume)
            {
                await ResumeJob(row);
            }
        }

        private async Task ResumeJob(ViewModels.JobRowViewModel row)
        {
            if (row == null) return;
            var oldJob = row.Job;

            // A capture that failed to start never ran. Retry it the way GO does, from the form,
            // so the start checks run again and a value fixed since (proxy, key, engine) is used.
            if (oldJob.Resume == Core.Jobs.JobResume.FromForm)
            {
                // A second click while this retry waits (Abyss fetch, Python lookup) would start it twice.
                if (!_retryingRows.Add(row)) return;
                try
                {
                    if (!ReferenceEquals(ListView_Jobs.SelectedItem, row))
                        ListView_Jobs.SelectedItem = row; // loads the capture into the form
                    // Only the job this retry queued replaces the row: another row may arrive meanwhile.
                    if (await RunStartAsync(unattended: false) != null)
                        RemoveJobRow(row);
                }
                finally
                {
                    _retryingRows.Remove(row);
                }
                return;
            }

            var options = oldJob.Options?.Clone() ?? BuildDownloadOptions();
            // The engine path is an app setting, not part of the job: a row that failed on a
            // missing engine must retry with the path set since.
            options.ExePath = EnginePath();
            bool edited = false;

            // If the user currently has this row selected and edited fields in the form, adopt the user's edits
            if (ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel sel && sel.Id == row.Id)
            {
                var inputUrl = TextBox_URL.Text?.Trim();
                if (!string.IsNullOrWhiteSpace(inputUrl) && inputUrl != oldJob.Options?.Input)
                {
                    options.Input = inputUrl;
                    edited = true;
                }
                var inputTitle = TextBox_Title.Text;
                if (!string.IsNullOrWhiteSpace(inputTitle))
                {
                    var cleanTitle = _utilityService.GetValidFileName(inputTitle);
                    if (cleanTitle != oldJob.Options?.SaveName)
                    {
                        options.SaveName = cleanTitle;
                        edited = true;
                    }
                }
                if (!string.IsNullOrWhiteSpace(TextBox_WorkDir.Text))
                {
                    var cleanDir = OptionValueNormalizer.NormalizeSaveDir(TextBox_WorkDir.Text);
                    if (cleanDir != oldJob.Options?.SaveDir)
                    {
                        options.SaveDir = cleanDir;
                        edited = true;
                    }
                }
            }

            // Ensure tmpDir retains previous download chunks
            if (!string.IsNullOrWhiteSpace(oldJob.TmpDir) && string.IsNullOrWhiteSpace(options.TmpDir))
            {
                options.TmpDir = oldJob.TmpDir;
            }

            // The name may have been taken since this row stopped; two jobs would write one file.
            if (CheckAndShowJobConflict(options.SaveDir, options.SaveName, options.TmpDir))
                return;

            var command = (!edited && !string.IsNullOrWhiteSpace(oldJob.Command))
                ? oldJob.Command
                : BuildArgsRE(options.Input ?? string.Empty);

            var newJob = CreateEngineDownloadJob(options, command);

            if (row.Progress > 0)
            {
                newJob.ReportProgress(row.Progress);
            }

            EnqueueDownloadJob(newJob);

            if (newJob.Id != oldJob.Id && _jobScheduler.Jobs.Contains(newJob))
                RemoveJobRow(row);
        }

        private readonly HashSet<ViewModels.JobRowViewModel> _retryingRows = new();

        private void RemoveJobRow(ViewModels.JobRowViewModel row)
        {
            _jobScheduler.Remove(row.Id);
            row.Detach();
            _jobRows.Remove(row);
        }

        private void Button_JobOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ViewModels.JobRowViewModel row)
            {
                var dir = row.Job.SaveDir;
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    StartShellTarget(dir);
                }
            }
        }

        private void Button_JobRemove_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ViewModels.JobRowViewModel row)
            {
                RemoveJobRow(row);
                if (_jobRows.Count == 0)
                {
                    Border_JobList.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void Button_SelectDir_Click(object sender, RoutedEventArgs e)
        {
            var selectedPath = _utilityService.SelectFolder("Choose a folder — downloads will be saved here");
            if (!string.IsNullOrEmpty(selectedPath))
            {
                TextBox_WorkDir.Text = selectedPath;
            }
        }

        private void Button_SelectCookiesFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                TextBox_CookiesFile.Text = dlg.FileName;
            }
        }

        private void Button_BrowseEngine_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Executables (*.exe)|*.exe|All Files (*.*)|*.*",
                Title = Services.LanguageService.Default.GetString("Str_ExePath", "N_m3u8DL-RE Path")
            };
            if (dlg.ShowDialog() == true)
            {
                ApplyEnginePath(dlg.FileName);
            }
        }

        /// <summary>
        /// Uses a chosen engine path now and writes it to the config, so Locate works without a restart.
        /// The path stays in effect for this session even when the write fails; the status line says so.
        /// </summary>
        public void ApplyEnginePath(string path)
        {
            if (TextBox_EXE != null)
                TextBox_EXE.Text = path;
            var saved = _configService.Save("config.txt", Services.MainWindowConfigMapper.Capture(this));
            RefreshValidationState(TextBox_EXE);
            RefreshEngineState();
            var (r, q) = GetJobCounts();
            UpdateSidebarBadge(r, q);
            if (!saved)
                SetStatus(Localize("Str_EnginePathSaveFailed", "The engine path is in use for this session, but it could not be saved."), isError: true);
        }

        private void Button_BrowseFFmpeg_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Executables (*.exe)|*.exe|All Files (*.*)|*.*",
                Title = Services.LanguageService.Default.GetString("Str_FFmpegPath", "FFmpeg Path")
            };
            if (dlg.ShowDialog() == true)
            {
                TextBox_FFmpegPath.Text = dlg.FileName;
                RefreshValidationState(TextBox_FFmpegPath);
            }
        }



        private void GetParameter()
        {
            RefreshOptionsOverview();
            RefreshFormHelp();
            if (_suspendParameterRefresh || TextBox_Parameter == null) return;
            // A command for an empty or invalid form would be copied and run as if it were real.
            var waiting = string.IsNullOrWhiteSpace(TextBox_URL.Text) || CountInvalidFields() > 0;
            if (Button_CopyCommand != null)
                Button_CopyCommand.IsEnabled = !waiting;
            if (waiting)
                TextBox_Parameter.Text = string.Empty;   // the box's hint (Str_CommandWaiting) says why
            // In Cloudflare bypass mode, preview the python command instead of N_m3u8DL-RE args
            else if (CheckBox_BypassCF?.IsChecked == true)
                TextBox_Parameter.Text = CfCommandBuilder.BuildCommand(BuildCfOptions());
            else
                TextBox_Parameter.Text = BuildArgsRE(TextBox_URL.Text);
        }

        // The save name a capture or the page title filled in; its helper line shows while the name is unchanged.
        private string? _autoSaveName;

        /// <summary>
        /// The New download form's helper lines: what the link is, the header preview, where the save
        /// name came from, and how many fields need fixing.
        /// </summary>
        private void RefreshFormHelp()
        {
            if (TextBox_URL == null || TextBox_Headers == null || Border_HeadersPreview == null)
                return;

            var (rows, more) = ViewModels.RequestHeaderPreview.Build(TextBox_Headers.Text);
            var linkHelp = TextBlock_URLError.Visibility == Visibility.Visible
                ? string.Empty
                : ViewModels.FormHelperText.Link(TextBox_URL.Text, rows.Count + more);
            TextBlock_URLHelp.Text = linkHelp;
            TextBlock_URLHelp.Visibility = linkHelp.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            // In Cloudflare mode the headers box itself sits on the form, so the preview would repeat it.
            ItemsControl_HeaderPreview.ItemsSource = rows;
            TextBlock_HeadersMore.Text = more > 0 ? Localize("Str_HeadersMore", "+ {0} more", more) : string.Empty;
            TextBlock_HeadersMore.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
            Border_HeadersPreview.Visibility = rows.Count + more > 0 && CheckBox_BypassCF?.IsChecked != true
                ? Visibility.Visible
                : Visibility.Collapsed;

            TextBlock_TitleHelp.Visibility = !string.IsNullOrEmpty(_autoSaveName) && TextBox_Title.Text == _autoSaveName
                ? Visibility.Visible
                : Visibility.Collapsed;

            var summary = ViewModels.FormHelperText.ErrorSummary(CountInvalidFields()) ?? string.Empty;
            if (TextBlock_FormErrorSummary.Text != summary)
            {
                TextBlock_FormErrorSummary.Text = summary;
                TextBlock_FormErrorSummary.Visibility = summary.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                // WPF announces a live region only when told to.
                if (summary.Length > 0)
                    (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(TextBlock_FormErrorSummary)
                        ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(TextBlock_FormErrorSummary))
                        ?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
            }
        }

        // Fields the inline validators marked invalid: the form's own plus every option field.
        private int CountInvalidFields()
        {
            var count = 0;
            foreach (var field in new Control?[] { TextBox_URL, TextBox_WorkDir })
                if (field?.Tag as string == "invalid") count++;
            foreach (var (_, _, control) in _optionControls)
                if (control.Tag as string == "invalid") count++;
            return count;
        }

        private void Hyperlink_EditHeaders_Click(object sender, RoutedEventArgs e)
        {
            ShowOptionsView(ViewModels.OptionSection.Network);
            Dispatcher.BeginInvoke(new Action(() => TextBox_Headers.Focus()), DispatcherPriority.Input);
        }

        private void ApplyValidationState(TextBox? textBox, bool isValid)
        {
            if (textBox == null)
                return;
            // Tag, not BorderBrush: see the "invalid" trigger in TextBoxStyle. Writing
            // BorderBrush here set a local value that outranked the style's IsFocused
            // trigger forever, leaving the primary URL field with no focus indicator.
            textBox.Tag = isValid ? null : "invalid";
        }

        private string? _lastImportedUrl;

        private void TextBox_WorkDir_LostFocus(object sender, RoutedEventArgs e) => RefreshValidationState(TextBox_WorkDir);

        // Start-time twin of RefreshValidationState: puts the message beside the field instead of in a pop-up.
        private void ShowFieldError(TextBox field, TextBlock errorBlock, string? message)
        {
            field.Tag = "invalid";
            errorBlock.Text = message ?? string.Empty;
            errorBlock.Visibility = Visibility.Visible;
            field.Focus();
            // Start found the error: the count, the section rows and the command must say so too.
            GetParameter();
        }

        private void RefreshValidationState(object? sender = null)
        {
            if (sender == null || sender == TextBox_URL)
            {
                string? err = null;
                if (TextBox_URL != null && !string.IsNullOrWhiteSpace(TextBox_URL.Text))
                {
                    err = ViewModels.NewDownloadValidation.ValidateLink(TextBox_URL.Text);
                }
                ApplyValidationState(TextBox_URL, TextBox_URL == null || string.IsNullOrWhiteSpace(TextBox_URL.Text) || err == null);
                if (TextBlock_URLError != null)
                {
                    TextBlock_URLError.Text = err ?? string.Empty;
                    TextBlock_URLError.Visibility = err == null ? Visibility.Collapsed : Visibility.Visible;
                }
                if (TextBlock_FormProblem != null)
                    TextBlock_FormProblem.Visibility = Visibility.Collapsed;
                if (TextBox_URL != null && TextBlock_ImportSummary != null)
                {
                    if (_batchScriptService.IsBatchInput(TextBox_URL.Text.Trim()))
                    {
                        try
                        {
                            TextBlock_ImportSummary.Text = ViewModels.ImportSummaryFormatter.FormatBatchImport(
                                Services.BatchScriptService.CountItems(TextBox_URL.Text.Trim()));
                            TextBlock_ImportSummary.Visibility = Visibility.Visible;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            // Only the count is lost here. Start reads the file again and reports why it cannot.
                            Trace.WriteLine($"Could not count the batch items: {ex.Message}");
                            TextBlock_ImportSummary.Visibility = Visibility.Collapsed;
                        }
                    }
                    else if (string.IsNullOrWhiteSpace(TextBox_URL.Text) || !string.Equals(TextBox_URL.Text, _lastImportedUrl, StringComparison.Ordinal))
                    {
                        TextBlock_ImportSummary.Text = string.Empty;
                        TextBlock_ImportSummary.Visibility = Visibility.Collapsed;
                    }
                }
            }
            if (sender == null || sender == TextBox_WorkDir)
            {
                var err = ViewModels.NewDownloadValidation.ValidateSaveFolder(TextBox_WorkDir?.Text);
                // The disk lookup waits until the user leaves the field: a stalled network drive
                // would otherwise freeze every keystroke.
                var notice = err == null && TextBox_WorkDir?.IsKeyboardFocusWithin != true
                    ? ViewModels.NewDownloadValidation.SaveFolderNotice(TextBox_WorkDir?.Text)
                    : null;
                ApplyValidationState(TextBox_WorkDir, err == null);
                if (notice != null && TextBox_WorkDir != null)
                    TextBox_WorkDir.Tag = "warn";
                if (TextBlock_WorkDirFree != null)
                {
                    // Like the notice, the drive is only read once the user leaves the field.
                    var free = err == null && notice == null && TextBox_WorkDir?.IsKeyboardFocusWithin != true
                        ? ViewModels.FormHelperText.FreeSpace(TextBox_WorkDir?.Text)
                        : null;
                    TextBlock_WorkDirFree.Text = free ?? string.Empty;
                    TextBlock_WorkDirFree.Visibility = free == null ? Visibility.Collapsed : Visibility.Visible;
                }
                if (TextBlock_WorkDirError != null)
                {
                    var message = err ?? notice;
                    TextBlock_WorkDirError.Text = message ?? string.Empty;
                    TextBlock_WorkDirError.SetResourceReference(TextBlock.ForegroundProperty, err != null ? "ErrorBrush" : "WarningBrush");
                    TextBlock_WorkDirError.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            if (sender == null || sender == TextBox_Proxy)
                ApplyValidationState(TextBox_Proxy, TextBox_Proxy == null || InputValidation.IsValidProxy(TextBox_Proxy.Text));
            if (sender == null || sender == TextBox_EXE)
            {
                var err = ViewModels.SettingsPathValidation.ValidateEnginePath(TextBox_EXE?.Text);
                ApplyValidationState(TextBox_EXE, err == null);
                if (TextBlock_EnginePathHelp != null)
                {
                    TextBlock_EnginePathHelp.Text = err ?? string.Empty;
                    TextBlock_EnginePathHelp.Visibility = err == null ? Visibility.Collapsed : Visibility.Visible;
                }
                if (Button_CheckNRe != null)
                {
                    Button_CheckNRe.IsEnabled = err == null;
                }
                if (err != null && TextBlock_NReStatus != null)
                {
                    SetLocalizedText(TextBlock_NReStatus, "Str_UpdateEngineNotFound", "N_m3u8DL-RE.exe not found");
                }
                RefreshEngineState();
            }
            if (sender == null || sender == TextBox_FFmpegPath)
            {
                var err = ViewModels.SettingsPathValidation.ValidateFFmpegPath(TextBox_FFmpegPath?.Text);
                ApplyValidationState(TextBox_FFmpegPath, err == null);
                RefreshSetupCheck();
                if (TextBlock_FFmpegPathHelp != null)
                {
                    TextBlock_FFmpegPathHelp.Text = err ?? string.Empty;
                    TextBlock_FFmpegPathHelp.Visibility = err == null ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            if (sender == null || sender == TextBox_VodDropParts)
                ApplyValidationState(TextBox_VodDropParts, TextBox_VodDropParts == null || InputValidation.IsValidVodPartIds(TextBox_VodDropParts.Text));
            if (sender == null || sender == TextBox_LiveCatchup)
            {
                var err = ViewModels.NewDownloadValidation.ValidateLiveCatchup(TextBox_LiveCatchup?.Text);
                ApplyValidationState(TextBox_LiveCatchup, err == null);
                if (TextBlock_LiveCatchupError != null)
                {
                    TextBlock_LiveCatchupError.Text = err ?? string.Empty;
                    TextBlock_LiveCatchupError.Visibility = err == null ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }

        internal string BuildArgsRE(string? inputOverride = null) => ArgsBuilder.Build(ArgsOptionsFromForm(inputOverride));

        private DownloadOptions ArgsOptionsFromForm(string? inputOverride = null)
        {
            var saveDir = OptionValueNormalizer.NormalizeSaveDir(TextBox_WorkDir.Text);
            var saveName = _utilityService.GetValidFileName(TextBox_Title.Text);
            var tmpDir = ResumePaths.ResolveTmpDir(
                TextBox_TmpDir?.Text,
                _activeResumeJob?.TmpDir,
                _activeResumeJob?.SaveName,
                saveDir,
                saveName);

            var options = new DownloadOptions
            {
                // Basic Settings
                Input = string.IsNullOrWhiteSpace(inputOverride) ? TextBox_URL.Text : inputOverride,
                SaveDir = saveDir,
                TmpDir = tmpDir,
                SaveName = saveName,
                Headers = TextBox_Headers.Text,
                BaseUrl = TextBox_Baseurl.Text,
                MuxImport = TextBox_MuxJson.Text?.Trim(),
                
                // Encryption
                Key = TextBox_Key.Text?.Trim(),
                CustomHLSKey = TextBox_CustomHLSKey?.Text?.Trim(),
                CustomHLSIv = TextBox_IV.Text?.Trim(),
                KeyTextFile = TextBox_KeyTextFile?.Text?.Trim(),
                DecryptionEngine = (Combo_DecryptionEngine?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "MP4DECRYPT",
                DecryptionBinaryPath = TextBox_DecryptionBinPath?.Text?.Trim(),
                MP4RealTimeDecryption = CheckBox_MP4RealTimeDecryption?.IsChecked == true,
                CustomHLSMethod = GetComboValue(Combo_CustomHLSMethod),
                
                // Network
                Proxy = TextBox_Proxy.Text?.Trim(),
                UseSystemProxy = CheckBox_DisableProxy?.IsChecked != true,
                
                // Time Range
                RangeStart = TextBox_RangeStart.Text,
                RangeEnd = TextBox_RangeEnd.Text,
                
                // Thread Settings
                ThreadCount = int.TryParse(TextBox_Max.Text, out var threadCount) ? threadCount : Environment.ProcessorCount,
                DownloadRetryCount = RetryCount,
                
                // Timeout & Speed
                HttpRequestTimeout = int.TryParse(TextBox_Timeout.Text, out var timeout) ? timeout : 100,
                MaxSpeed = TextBox_MaxSpeed.Text?.Trim(),
                
                // Boolean Options (original)
                DelAfterDone = CheckBox_Del.IsChecked == true,
                NoDateInfo = CheckBox_DisableDate.IsChecked == true,
                SkipDownload = CheckBox_ParserOnly.IsChecked == true,
                SkipMerge = CheckBox_DisableMerge.IsChecked == true,
                BinaryMerge = CheckBox_BinaryMerge.IsChecked == true,
                CheckSegmentsCount = CheckBox_DisableCheck?.IsChecked != true,
                ConcurrentDownload = CheckBox_Concurrent?.IsChecked == true,
                SubOnly = CheckBox_SubOnly?.IsChecked == true,
                AutoSubtitleFix = CheckBox_AutoSubFix?.IsChecked == true,
                AutoSelect = CheckBox_AutoSelect?.IsChecked == true,
                
                // Subtitle Format
                SubFormat = (Combo_SubFormat?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "SRT",
                
                // Mux After Done
                MuxAfterDone = CheckBox_MuxAfterDone?.IsChecked == true,
                MuxFormat = (Combo_MuxFormat?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "mp4",
                Muxer = (Combo_Muxer?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "ffmpeg",
                MuxBinPath = TextBox_MuxBinPath?.Text?.Trim(),
                MuxKeepFiles = CheckBox_MuxKeepFiles?.IsChecked == true,
                MuxSkipSubtitle = CheckBox_MuxSkipSub?.IsChecked == true,
                
                // Live Recording
                LivePerformAsVod = CheckBox_LivePerformAsVod?.IsChecked == true,
                LiveRealTimeMerge = CheckBox_LiveRealTimeMerge?.IsChecked == true,
                LiveKeepSegments = CheckBox_LiveKeepSegments?.IsChecked != false,
                LivePipeMux = CheckBox_LivePipeMux?.IsChecked == true,
                LiveFixVttByAudio = CheckBox_LiveFixVttByAudio?.IsChecked == true,
                LiveRecordLimit = TextBox_LiveRecordLimit?.Text?.Trim(),
                LiveWaitTime = int.TryParse(TextBox_LiveWaitTime?.Text, out var waitTime) ? waitTime : null,
                LiveTakeCount = int.TryParse(TextBox_LiveTakeCount?.Text, out var takeCount) ? takeCount : 16,
                LiveIdleTimeout = int.TryParse(TextBox_LiveIdleTimeout?.Text, out var idleTimeout) ? idleTimeout : null,
                LiveCatchup = TextBox_LiveCatchup?.Text?.Trim(),
                
                // Stream Selection
                SelectVideo = TextBox_SelectVideo?.Text?.Trim(),
                SelectAudio = CheckBox_AudioOnly?.IsChecked == true 
                    ? (string.IsNullOrWhiteSpace(TextBox_SelectAudio?.Text) ? "best" : TextBox_SelectAudio.Text.Trim()) 
                    : TextBox_SelectAudio?.Text?.Trim(),
                SelectSubtitle = TextBox_SelectSubtitle?.Text?.Trim(),
                DropVideo = CheckBox_AudioOnly?.IsChecked == true ? ".*" : TextBox_DropVideo?.Text?.Trim(),
                DropAudio = TextBox_DropAudio?.Text?.Trim(),
                DropSubtitle = TextBox_DropSubtitle?.Text?.Trim(),
                
                // Advanced Settings
                SavePattern = TextBox_SavePattern?.Text?.Trim(),
                LogFilePath = TextBox_LogFilePath?.Text?.Trim(),
                FFmpegBinaryPath = TextBox_FFmpegPath?.Text?.Trim(),
                MkvmergeBinaryPath = string.Equals((Combo_Muxer?.SelectedItem as ComboBoxItem)?.Content?.ToString(), "mkvmerge", StringComparison.OrdinalIgnoreCase) ? TextBox_MuxBinPath?.Text?.Trim() : null,
                AdKeyword = TextBox_AdKeyword?.Text?.Trim(),
                UrlProcessorArgs = TextBox_UrlProcessorArgs?.Text?.Trim(),
                TaskStartAt = TextBox_TaskStartAt?.Text?.Trim(),
                CookiesFile = TextBox_CookiesFile?.Text?.Trim(),
                NetworkInterface = TextBox_NetworkInterface?.Text?.Trim(),
                VodDropParts = TextBox_VodDropParts?.Text?.Trim(),
                LogLevel = (Combo_LogLevel?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "INFO",
                UILanguage = GetComboValue(Combo_UILanguage),
                AppendUrlParams = CheckBox_AppendUrlParams?.IsChecked == true,
                NoLog = CheckBox_NoLog?.IsChecked == true,
                WriteMetaJson = CheckBox_WriteMetaJson?.IsChecked != false,
                UseFFmpegConcatDemuxer = CheckBox_UseFFmpegConcat?.IsChecked == true,
                AllowHlsMultiExtMap = CheckBox_AllowHlsMultiExtMap?.IsChecked == true,
                ForceAnsiConsole = CheckBox_ForceAnsiConsole?.IsChecked == true,
                // Forced on: the GUI parses redirected output, and escape sequences make
                // it unreadable.
                NoAnsiColor = true,
                DisableUpdateCheck = CheckBox_DisableUpdateCheck?.IsChecked == true,
            };

            return options;
        }

        /// <summary>Makes each batch line's arguments from the form as it is now. The script is
        /// built after an await, when the form may show a row the user opened meanwhile.</summary>
        private Func<string, string, string> BatchItemArgsFromForm()
        {
            var form = ArgsOptionsFromForm();
            var tmpOverride = TextBox_TmpDir?.Text;
            var resumeTmp = _activeResumeJob?.TmpDir;
            var resumeName = _activeResumeJob?.SaveName;
            return (input, title) =>
            {
                var item = form.Clone();
                item.Input = input;
                // Each line saves under its own title.
                item.SaveName = _utilityService.GetValidFileName(title);
                item.TmpDir = ResumePaths.ResolveTmpDir(tmpOverride, resumeTmp, resumeName, item.SaveDir, item.SaveName);
                return ArgsBuilder.Build(item);
            };
        }

        private string? EnginePath() =>
            string.IsNullOrWhiteSpace(TextBox_EXE?.Text) ? null : TextBox_EXE.Text.Trim();

        /// <summary>
        /// Build the full DownloadOptions object from current UI state, including ExePath.
        /// Used by StartDownloadAsync so IDownloadService manages the process lifecycle.
        /// </summary>
        /// <summary>The number in the box; the default when it holds none, so what is sent never depends on the engine.</summary>
        private int RetryCount =>
            int.TryParse(TextBox_Retry.Text, out var retries) && retries >= 0 ? retries : new DownloadOptions().DownloadRetryCount;

        internal DownloadOptions BuildDownloadOptions()
        {
            var saveDir = OptionValueNormalizer.NormalizeSaveDir(TextBox_WorkDir.Text);
            var saveName = _utilityService.GetValidFileName(TextBox_Title.Text);
            var tmpDir = ResumePaths.ResolveTmpDir(
                TextBox_TmpDir?.Text,
                _activeResumeJob?.TmpDir,
                _activeResumeJob?.SaveName,
                saveDir,
                saveName,
                TextBox_URL.Text);

            return new DownloadOptions
            {
                // EXE path — lets DownloadService use the GUI-configured binary
                ExePath = EnginePath(),

                // Basic Settings
                Input = TextBox_URL.Text,
                SaveDir = saveDir,
                TmpDir = tmpDir,
                SaveName = saveName,
                Headers = TextBox_Headers.Text,
                BaseUrl = TextBox_Baseurl.Text,
                MuxImport = TextBox_MuxJson.Text?.Trim(),

                // Encryption
                Key = TextBox_Key.Text?.Trim(),
                CustomHLSKey = TextBox_CustomHLSKey?.Text?.Trim(),
                CustomHLSIv = TextBox_IV.Text?.Trim(),
                KeyTextFile = TextBox_KeyTextFile?.Text?.Trim(),
                DecryptionEngine = (Combo_DecryptionEngine?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "MP4DECRYPT",
                DecryptionBinaryPath = TextBox_DecryptionBinPath?.Text?.Trim(),
                MP4RealTimeDecryption = CheckBox_MP4RealTimeDecryption?.IsChecked == true,
                CustomHLSMethod = GetComboValue(Combo_CustomHLSMethod),

                // Network
                Proxy = TextBox_Proxy.Text?.Trim(),
                UseSystemProxy = CheckBox_DisableProxy?.IsChecked != true,

                // Time Range
                RangeStart = TextBox_RangeStart.Text,
                RangeEnd = TextBox_RangeEnd.Text,

                // Thread Settings
                ThreadCount = int.TryParse(TextBox_Max.Text, out var threadCount) ? threadCount : Environment.ProcessorCount,
                DownloadRetryCount = RetryCount,

                // Timeout & Speed
                HttpRequestTimeout = int.TryParse(TextBox_Timeout.Text, out var timeout) ? timeout : 100,
                MaxSpeed = TextBox_MaxSpeed.Text?.Trim(),

                // Boolean Options
                DelAfterDone = CheckBox_Del.IsChecked == true,
                NoDateInfo = CheckBox_DisableDate.IsChecked == true,
                SkipDownload = CheckBox_ParserOnly.IsChecked == true,
                SkipMerge = CheckBox_DisableMerge.IsChecked == true,
                BinaryMerge = CheckBox_BinaryMerge.IsChecked == true,
                CheckSegmentsCount = CheckBox_DisableCheck?.IsChecked != true,
                ConcurrentDownload = CheckBox_Concurrent?.IsChecked == true,
                SubOnly = CheckBox_SubOnly?.IsChecked == true,
                AutoSubtitleFix = CheckBox_AutoSubFix?.IsChecked == true,
                AutoSelect = CheckBox_AutoSelect?.IsChecked == true,

                // Subtitle Format
                SubFormat = (Combo_SubFormat?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "SRT",

                // Mux After Done
                MuxAfterDone = CheckBox_MuxAfterDone?.IsChecked == true,
                MuxFormat = (Combo_MuxFormat?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "mp4",
                Muxer = (Combo_Muxer?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "ffmpeg",
                MuxBinPath = TextBox_MuxBinPath?.Text?.Trim(),
                MuxKeepFiles = CheckBox_MuxKeepFiles?.IsChecked == true,
                MuxSkipSubtitle = CheckBox_MuxSkipSub?.IsChecked == true,

                // Live Recording
                LivePerformAsVod = CheckBox_LivePerformAsVod?.IsChecked == true,
                LiveRealTimeMerge = CheckBox_LiveRealTimeMerge?.IsChecked == true,
                LiveKeepSegments = CheckBox_LiveKeepSegments?.IsChecked != false,
                LivePipeMux = CheckBox_LivePipeMux?.IsChecked == true,
                LiveFixVttByAudio = CheckBox_LiveFixVttByAudio?.IsChecked == true,
                LiveRecordLimit = TextBox_LiveRecordLimit?.Text?.Trim(),
                LiveWaitTime = int.TryParse(TextBox_LiveWaitTime?.Text, out var waitTime) ? waitTime : null,
                LiveTakeCount = int.TryParse(TextBox_LiveTakeCount?.Text, out var takeCount) ? takeCount : 16,
                LiveIdleTimeout = int.TryParse(TextBox_LiveIdleTimeout?.Text, out var idleTimeout) ? idleTimeout : null,
                LiveCatchup = TextBox_LiveCatchup?.Text?.Trim(),

                // Stream Selection
                SelectVideo = TextBox_SelectVideo?.Text?.Trim(),
                SelectAudio = CheckBox_AudioOnly?.IsChecked == true
                    ? (string.IsNullOrWhiteSpace(TextBox_SelectAudio?.Text) ? "best" : TextBox_SelectAudio.Text.Trim())
                    : TextBox_SelectAudio?.Text?.Trim(),
                SelectSubtitle = TextBox_SelectSubtitle?.Text?.Trim(),
                DropVideo = CheckBox_AudioOnly?.IsChecked == true ? ".*" : TextBox_DropVideo?.Text?.Trim(),
                DropAudio = TextBox_DropAudio?.Text?.Trim(),
                DropSubtitle = TextBox_DropSubtitle?.Text?.Trim(),

                // Advanced Settings
                SavePattern = TextBox_SavePattern?.Text?.Trim(),
                LogFilePath = TextBox_LogFilePath?.Text?.Trim(),
                FFmpegBinaryPath = TextBox_FFmpegPath?.Text?.Trim(),
                MkvmergeBinaryPath = string.Equals((Combo_Muxer?.SelectedItem as ComboBoxItem)?.Content?.ToString(), "mkvmerge", StringComparison.OrdinalIgnoreCase) ? TextBox_MuxBinPath?.Text?.Trim() : null,
                AdKeyword = TextBox_AdKeyword?.Text?.Trim(),
                UrlProcessorArgs = TextBox_UrlProcessorArgs?.Text?.Trim(),
                TaskStartAt = TextBox_TaskStartAt?.Text?.Trim(),
                CookiesFile = TextBox_CookiesFile?.Text?.Trim(),
                NetworkInterface = TextBox_NetworkInterface?.Text?.Trim(),
                VodDropParts = TextBox_VodDropParts?.Text?.Trim(),
                LogLevel = (Combo_LogLevel?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "INFO",
                UILanguage = GetComboValue(Combo_UILanguage),
                AppendUrlParams = CheckBox_AppendUrlParams?.IsChecked == true,
                NoLog = CheckBox_NoLog?.IsChecked == true,
                WriteMetaJson = CheckBox_WriteMetaJson?.IsChecked != false,
                UseFFmpegConcatDemuxer = CheckBox_UseFFmpegConcat?.IsChecked == true,
                AllowHlsMultiExtMap = CheckBox_AllowHlsMultiExtMap?.IsChecked == true,
                // Forced on: the GUI parses redirected output, and escape sequences make
                // it unreadable.
                NoAnsiColor = true,
                DisableUpdateCheck = CheckBox_DisableUpdateCheck?.IsChecked == true,
                AutoRetryCount = CheckBox_AutoRetry?.IsChecked == true ? 3 : 0,
                AutoCfFallback = CheckBox_AutoCfFallback?.IsChecked == true,
                CfReferer = TextBox_CFReferer?.Text?.Trim(),
                CfCookie = TextBox_CFCookie?.Text?.Trim(),
                CfImpersonate = (Combo_CFImpersonate?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "chrome",
                CfKeepSegments = CheckBox_CFKeepSegs?.IsChecked == true,
                AllowMissingSegments = CheckBox_AllowMissingSegments?.IsChecked == true,
            };
        }

        /// <summary>
        /// Get ComboBox selected value, returning null for the first (localized "(Default)") item or empty selections.
        /// </summary>
        private static string? GetComboValue(WpfComboBox? combo)
        {
            // Index 0 is always the localized default item, so compare by position, not by text.
            if (combo is null || combo.SelectedIndex <= 0) return null;
            var value = (combo.SelectedItem as ComboBoxItem)?.Content?.ToString();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }


        private void TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshValidationState(sender);
            GetParameter();
        }

        // Checked, not Click: arrow-key and assistive-technology selection check a RadioButton without raising Click.
        private void RadioButton_MediaMode_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncingMediaMode) return;
            _mediaModeChoice.SelectMode(
                ReferenceEquals(sender, RadioButton_MediaModeAudioOnly) ? ViewModels.MediaMode.AudioOnly :
                ReferenceEquals(sender, RadioButton_MediaModeSubOnly) ? ViewModels.MediaMode.SubtitlesOnly :
                ViewModels.MediaMode.All);
            SyncMediaModeUi();
            SyncDependentControlStates();
            GetParameter();
        }

        // Pushes the one MediaModeChoice into the strip and the two Options checkboxes.
        // The guard keeps the events those writes raise from coming back in.
        private void SyncMediaModeUi()
        {
            var wasSyncing = _syncingMediaMode;
            _syncingMediaMode = true;
            try
            {
                if (RadioButton_MediaModeAll != null)
                    RadioButton_MediaModeAll.IsChecked = _mediaModeChoice.Mode == ViewModels.MediaMode.All;
                if (RadioButton_MediaModeAudioOnly != null)
                    RadioButton_MediaModeAudioOnly.IsChecked = _mediaModeChoice.Mode == ViewModels.MediaMode.AudioOnly;
                if (RadioButton_MediaModeSubOnly != null)
                    RadioButton_MediaModeSubOnly.IsChecked = _mediaModeChoice.Mode == ViewModels.MediaMode.SubtitlesOnly;

                if (CheckBox_AudioOnly != null && CheckBox_AudioOnly.IsChecked != _mediaModeChoice.AudioOnly)
                    CheckBox_AudioOnly.IsChecked = _mediaModeChoice.AudioOnly;
                if (CheckBox_SubOnly != null && CheckBox_SubOnly.IsChecked != _mediaModeChoice.SubtitlesOnly)
                    CheckBox_SubOnly.IsChecked = _mediaModeChoice.SubtitlesOnly;
            }
            finally
            {
                _syncingMediaMode = wasSyncing;
            }
        }

        private void CheckBoxChanged(object sender, RoutedEventArgs e)
        {
            if (!_syncingMediaMode)
            {
                if (ReferenceEquals(sender, CheckBox_AudioOnly))
                {
                    _mediaModeChoice.SetAudioOnly(CheckBox_AudioOnly.IsChecked == true);
                    SyncMediaModeUi();
                }
                else if (ReferenceEquals(sender, CheckBox_SubOnly))
                {
                    _mediaModeChoice.SetSubtitlesOnly(CheckBox_SubOnly.IsChecked == true);
                    SyncMediaModeUi();
                }
            }
            SyncDependentControlStates();
            GetParameter();
            if (IsLoaded && ReferenceEquals(sender, CheckBox_BypassCF))
                Dispatcher.BeginInvoke(new Action(RefreshOptionsOverview), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// Reflects option dependencies in the UI instead of silently overriding them at
        /// build time. Every field disabled here is one BuildArgsRE would otherwise
        /// discard while the user kept looking at the value they typed.
        /// </summary>
        private void SyncDependentControlStates()
        {
            var audioOnly = CheckBox_AudioOnly?.IsChecked == true;
            if (TextBox_SelectAudio != null)
            {
                TextBox_SelectAudio.IsEnabled = !audioOnly;
                TextBox_SelectAudio.ToolTip = audioOnly
                    ? "Overridden by Audio Only, which forces the best audio track."
                    : "Regex selecting which audio track to download";
            }
            if (TextBox_DropVideo != null)
            {
                TextBox_DropVideo.IsEnabled = !audioOnly;
                TextBox_DropVideo.ToolTip = audioOnly
                    ? "Overridden by Audio Only, which drops every video track."
                    : "Regex selecting which video tracks to discard";
            }

            var bypassCf = CheckBox_BypassCF?.IsChecked == true;
            if (Border_CfScopeWarning != null)
                Border_CfScopeWarning.Visibility = bypassCf ? Visibility.Visible : Visibility.Collapsed;
            if (Border_CfHeroScopeWarning != null)
                Border_CfHeroScopeWarning.Visibility = bypassCf ? Visibility.Visible : Visibility.Collapsed;
            if (Panel_CfHeroFields != null)
                Panel_CfHeroFields.Visibility = bypassCf ? Visibility.Visible : Visibility.Collapsed;
            // The Cloudflare script ignores these four options, so the form switches go quiet.
            if (Grid_QuickSwitches != null)
            {
                foreach (var quickSwitch in new[] { Switch_AutoSelect, Switch_DelTmp, Switch_Concurrent, Switch_ParserOnly })
                    quickSwitch.IsEnabled = !bypassCf;
                TextBlock_QuickSwitchesCfNote.Visibility = bypassCf ? Visibility.Visible : Visibility.Collapsed;
            }

            SwitchHosting(Host_Headers_Hero, Host_Headers_Network, Label_Headers_Network, TextBox_Headers, bypassCf);
            SwitchHosting(Host_Threads_Hero, Host_Threads_Network, Panel_Threads_Network, TextBox_Max, bypassCf);
            if (Panel_Threads_Network?.Parent is Grid { ActualWidth: > 0 } limits)
                Views.Reflow.Apply(limits, limits.ActualWidth);

            // The dependent CF fields are meaningless until the mode is on.
            foreach (var control in new System.Windows.Controls.Control?[]
                     { Combo_CFEngine, Combo_CFImpersonate, TextBox_CFReferer, TextBox_CFCookie, CheckBox_CFKeepSegs })
            {
                if (control != null)
                    control.IsEnabled = bypassCf;
            }

            RefreshEngineState();
        }

        private void Combo_SubFormat_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_MuxFormat_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_Muxer_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_DecryptionEngine_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_HLSMethod_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_LogLevel_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_UILanguage_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_CFImpersonate_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_CFEngine_SelectionChanged(object sender, SelectionChangedEventArgs e) => GetParameter();
        private void Combo_GuiLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suspendParameterRefresh) return;
            var lang = (Combo_GuiLanguage.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? Combo_GuiLanguage.SelectedValue?.ToString();
            if (!string.IsNullOrEmpty(lang))
            {
                Services.LanguageService.Default.SetLanguage(lang);
            }
        }

        private void Combo_Theme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suspendParameterRefresh) return;
            var theme = (Combo_Theme.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? Combo_Theme.SelectedValue?.ToString();
            if (!string.IsNullOrEmpty(theme))
            {
                Services.ThemeManager.Apply(theme);
                UpdateHeaderThemeButtonVisuals();
            }
        }

        private void SyncThemeCombo()
        {
            Services.MainWindowConfigMapper.RestoreComboByTag(Combo_Theme, Services.ThemeManager.Current);
        }
        public ShellPage CurrentPage { get; private set; } = ShellPage.Downloads;

        public void NavigateTo(ShellPage page)
        {
            CurrentPage = page;
            ShowComposeView();

            if (Page_Downloads != null)
                Page_Downloads.Visibility = page == ShellPage.Downloads ? Visibility.Visible : Visibility.Collapsed;
            if (Page_NewDownload != null)
                Page_NewDownload.Visibility = page == ShellPage.NewDownload ? Visibility.Visible : Visibility.Collapsed;
            if (Page_Settings != null)
                Page_Settings.Visibility = page == ShellPage.Settings ? Visibility.Visible : Visibility.Collapsed;

            if (Nav_Downloads != null && Nav_Downloads.IsChecked != (page == ShellPage.Downloads))
                Nav_Downloads.IsChecked = page == ShellPage.Downloads;
            if (Nav_NewDownload != null && Nav_NewDownload.IsChecked != (page == ShellPage.NewDownload))
                Nav_NewDownload.IsChecked = page == ShellPage.NewDownload;
            if (Nav_Settings != null && Nav_Settings.IsChecked != (page == ShellPage.Settings))
                Nav_Settings.IsChecked = page == ShellPage.Settings;
        }

        internal void ShowOptionsView(ViewModels.OptionSection section)
        {
            if (Grid_ComposeView != null)
                Grid_ComposeView.Visibility = Visibility.Collapsed;
            if (Grid_OptionsView != null)
                Grid_OptionsView.Visibility = Visibility.Visible;
            if (TabControl_Main != null)
            {
                TabControl_Main.SelectedIndex = section == ViewModels.OptionSection.Cloudflare
                    ? (int)ViewModels.OptionSection.Network
                    : (int)section;
            }
        }

        internal void ShowComposeView()
        {
            if (Grid_OptionsView != null)
                Grid_OptionsView.Visibility = Visibility.Collapsed;
            if (Grid_ComposeView != null)
                Grid_ComposeView.Visibility = Visibility.Visible;
        }

        /// <summary>The section row that last opened the options view; Back returns keyboard focus to it.</summary>
        private ViewModels.OptionSection _lastOptionSection;

        private void Button_OptionSection_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: ViewModels.OptionSection section })
                return;

            _lastOptionSection = section;
            ShowOptionsView(section);
            // The row that had focus is now hidden, so keyboard users would be left nowhere.
            // Deferred until the options view has been laid out and can take focus.
            Dispatcher.BeginInvoke(new Action(() => (TabControl_Main.SelectedItem as UIElement)?.Focus()), DispatcherPriority.Input);
        }

        private void Button_OptionsBack_Click(object sender, RoutedEventArgs e)
        {
            ShowComposeView();
            var row = FindName($"Button_OptionSection_{_lastOptionSection}") as UIElement;
            Dispatcher.BeginInvoke(new Action(() => row?.Focus()), DispatcherPriority.Input);
        }

        // A dot can only be drawn on a visible control, so redraw once a view (or a hosted field on the form) shows.
        private void OptionHost_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true)
                Dispatcher.BeginInvoke(new Action(RefreshOptionsOverview), DispatcherPriority.Loaded);
        }

        private void TabControl_Main_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, TabControl_Main))
                Dispatcher.BeginInvoke(new Action(RefreshOptionsOverview), DispatcherPriority.Loaded);
        }

        private void InitializeOptionChangeTracking()
        {
            if (TabControl_Main == null)
                return;

            var cfGroup = FindAncestorGroupBox(CheckBox_BypassCF);

            for (int tabIndex = 0; tabIndex < TabControl_Main.Items.Count; tabIndex++)
            {
                if (TabControl_Main.Items[tabIndex] is not TabItem tab)
                    continue;

                var tabSection = (ViewModels.OptionSection)tabIndex;
                foreach (var control in EnumerateOptionControls(tab.Content))
                {
                    if (control.Name is "CheckBox_AudioOnly" or "CheckBox_SubOnly")
                        continue;

                    var section = tabSection == ViewModels.OptionSection.Network &&
                                  cfGroup != null &&
                                  ReferenceEquals(FindAncestorGroupBox(control), cfGroup)
                        ? ViewModels.OptionSection.Cloudflare
                        : tabSection;

                    _optionControls.Add((control.Name, section, control));
                }
            }

            _optionTracker.SetDefaults(ReadOptionValues());
            RefreshOptionsOverview();
        }

        private static System.Windows.Controls.GroupBox? FindAncestorGroupBox(DependencyObject? node)
        {
            var current = node;
            while (current != null)
            {
                if (current is System.Windows.Controls.GroupBox groupBox)
                    return groupBox;
                current = LogicalTreeHelper.GetParent(current);
            }
            return null;
        }

        private static IEnumerable<System.Windows.Controls.Control> EnumerateOptionControls(object? root)
        {
            if (root is not DependencyObject dep)
                yield break;

            if (dep is System.Windows.Controls.Control ctrl &&
                (ctrl is TextBox || ctrl is System.Windows.Controls.CheckBox || ctrl is WpfComboBox) &&
                !string.IsNullOrEmpty(ctrl.Name))
            {
                yield return ctrl;
            }

            foreach (var child in LogicalTreeHelper.GetChildren(dep))
            {
                foreach (var nested in EnumerateOptionControls(child))
                    yield return nested;
            }
        }

        internal IReadOnlyList<ViewModels.OptionValue> ReadOptionValues()
        {
            var values = new List<ViewModels.OptionValue>(_optionControls.Count);
            foreach (var (name, section, control) in _optionControls)
            {
                var value = control switch
                {
                    TextBox tb => tb.Text ?? string.Empty,
                    System.Windows.Controls.CheckBox cb => cb.IsChecked == true ? "1" : "0",
                    WpfComboBox combo => combo.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => string.Empty
                };
                values.Add(new ViewModels.OptionValue(name, section, value));
            }
            return values;
        }

        /// <summary>
        /// Rewrites the Options overview from the form: each section's summary and changed count,
        /// the tab counts, the "Changed" status on each option and the dots on visible changed options.
        /// </summary>
        private void RefreshOptionsOverview()
        {
            if (!_optionTracker.HasDefaults)
                return;

            var current = ReadOptionValues();
            var changed = _optionTracker.Changed(current);

            string FormatCount(int count) =>
                count > 0 ? Localize("Str_OptionsChangedCount", "{0} changed", count) : string.Empty;

            // Text and screen-reader status say the same thing; an empty status is cleared, not set to "".
            static void SetStatus(DependencyObject? target, string text)
            {
                if (target == null) return;
                if (text.Length == 0)
                    target.ClearValue(System.Windows.Automation.AutomationProperties.ItemStatusProperty);
                else
                    System.Windows.Automation.AutomationProperties.SetItemStatus(target, text);
            }

            if (TextBlock_OptionsTotalChanged != null)
                TextBlock_OptionsTotalChanged.Text = FormatCount(changed.Count);

            var config = Services.MainWindowConfigMapper.Capture(this);
            var cloudflareCount = _optionTracker.CountIn(ViewModels.OptionSection.Cloudflare, current);
            foreach (ViewModels.OptionSection section in Enum.GetValues<ViewModels.OptionSection>())
            {
                var sectionCount = _optionTracker.CountIn(section, current);
                var rowText = FormatCount(sectionCount);
                if (FindName($"TextBlock_OptionChanged_{section}") is TextBlock rowCount)
                    rowCount.Text = rowText;
                if (FindName($"TextBlock_OptionSummary_{section}") is TextBlock rowSummary)
                {
                    // A section with a field the validators rejected says so instead, so the
                    // "Fix N things" line under the title points somewhere.
                    var invalid = _optionControls.Count(o => o.Section == section && o.Control.Tag as string == "invalid");
                    rowSummary.Text = invalid switch
                    {
                        0 => ViewModels.OptionSummaryBuilder.Build(section, config, sectionCount),
                        1 => Localize("Str_SectionFixOne", "1 field needs a fix"),
                        _ => Localize("Str_SectionFixMany", "{0} fields need a fix", invalid)
                    };
                    rowSummary.SetResourceReference(TextBlock.ForegroundProperty, invalid > 0 ? "ErrorBrush" : "InkMutedBrush");
                    // The row's name is the section; screen readers read the summary as its description.
                    if (FindName($"Button_OptionSection_{section}") is DependencyObject row)
                        System.Windows.Automation.AutomationProperties.SetHelpText(row, rowSummary.Text);
                }
                SetStatus(FindName($"Button_OptionSection_{section}") as DependencyObject, rowText);

                if (section == ViewModels.OptionSection.Cloudflare)
                    continue;

                // The Cloudflare group sits inside the Network tab, so that tab counts it too.
                var tabCountValue = sectionCount +
                                    (section == ViewModels.OptionSection.Network ? cloudflareCount : 0);
                var tabText = FormatCount(tabCountValue);
                if (FindName($"TextBlock_TabChanged_{section}") is TextBlock tabCount)
                {
                    // The tooltip and the screen-reader status keep the words.
                    tabCount.Text = TabControl_Main?.ActualWidth is > 0 and < ShortTabCountsBelow && tabCountValue > 0 ? tabCountValue.ToString() : tabText;
                    tabCount.ToolTip = tabText;
                    tabCount.Visibility = tabCountValue > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                SetStatus(TabControl_Main?.Items[(int)section] as DependencyObject, tabText);
            }

            var changedStatus = Localize("Str_OptionChangedStatus", "Changed");
            foreach (var (name, _, control) in _optionControls)
            {
                var isChanged = changed.Contains(name);
                SetStatus(control, isChanged ? changedStatus : string.Empty);

                // Keep a dot that is still right; SwitchHosting can move a control to another layer.
                var layer = isChanged && control.IsVisible ? System.Windows.Documents.AdornerLayer.GetAdornerLayer(control) : null;
                if (_changedDotAdorners.TryGetValue(control, out var dot))
                {
                    if (ReferenceEquals(dot.Layer, layer))
                        continue;
                    dot.Layer.Remove(dot.Adorner);
                    _changedDotAdorners.Remove(control);
                }
                if (layer == null)
                    continue;

                var adorner = new Views.ChangedDotAdorner(control);
                layer.Add(adorner);
                _changedDotAdorners[control] = (layer, adorner);
            }
        }

        private void Nav_Downloads_Checked(object sender, RoutedEventArgs e) => NavigateTo(ShellPage.Downloads);
        private void Nav_NewDownload_Checked(object sender, RoutedEventArgs e) => NavigateTo(ShellPage.NewDownload);
        private void Nav_Settings_Checked(object sender, RoutedEventArgs e) => NavigateTo(ShellPage.Settings);
        private void Button_NewDownload_Click(object sender, RoutedEventArgs e) => NavigateTo(ShellPage.NewDownload);

        private void NarrowLayout_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateNarrowLayouts();

        private void Grid_JobTable_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateJobColumns(e.NewSize.Width);

        /// <summary>
        /// Below this window width the sidebar becomes an icon rail, at the width Windows' own
        /// navigation view does. The 232 px sidebar would otherwise take a third of a snapped window.
        /// </summary>
        public const double CompactSidebarBelow = 1008;

        private bool? _sidebarCompact;

        /// <summary>
        /// The log and command panel is 150 px tall. A short window (a 720p screen at 150% leaves
        /// a page about 380 px tall) gives it less, so the status strip and four job rows still show.
        /// </summary>
        private void Page_Downloads_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            const double ListAndStrip = 290, Shortest = 72, Tallest = 150;
            Grid_OutputContent.Height = Math.Clamp(e.NewSize.Height - ListAndStrip, Shortest, Tallest);
        }

        private void Grid_Shell_SizeChanged(object sender, SizeChangedEventArgs e) =>
            UpdateSidebarMode(e.NewSize.Width < CompactSidebarBelow);

        private void UpdateSidebarMode(bool compact)
        {
            if (_sidebarCompact == compact)
                return;
            _sidebarCompact = compact;

            // Labels hide through ShellLabelVisibility; each icon then carries its name as a tooltip.
            Grid_Shell.Resources["ShellLabelVisibility"] = compact ? Visibility.Collapsed : Visibility.Visible;
            Grid_Shell.Resources["ShellRailToolTips"] = compact;
            Column_Sidebar.Width = new GridLength(compact ? 64 : 232);
            Border_Sidebar.Padding = compact ? new Thickness(10, 14, 10, 12) : new Thickness(14, 14, 12, 12);
            Grid_Brand.Margin = compact ? new Thickness(6, 2, 0, 18) : new Thickness(2, 2, 2, 18);

            Panel_WindowControls.Orientation = compact ? System.Windows.Controls.Orientation.Vertical : System.Windows.Controls.Orientation.Horizontal;
            Panel_WindowControls.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Button_HeaderTopMost.Margin = compact ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 4, 0);

            // Stream Bridge keeps its status dot, centered in the rail.
            Border_StreamBridge.Padding = compact ? new Thickness(0, 9, 0, 9) : new Thickness(10);
            Panel_StreamBridgeHeader.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Panel_StreamBridgeHeader.Margin = compact ? new Thickness(0) : new Thickness(0, 0, 0, 4);
            Ellipse_StreamBridge.Margin = compact ? new Thickness(0) : new Thickness(0, 0, 6, 0);

            // Labels are gone, so the job count and the update notice show another way.
            UpdateSidebarBadge(_activeJobs.Running, _activeJobs.Queued);
            ShowUpdateBadge();
        }

        // Below this width "9 changed" on the option tabs would squeeze the fields beside them.
        private const double ShortTabCountsBelow = 640;

        private void TabControl_Main_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width < ShortTabCountsBelow != e.PreviousSize.Width < ShortTabCountsBelow)
                RefreshOptionsOverview();
        }

        /// <summary>
        /// Drops the job table's optional columns on a narrow window so Name keeps its room
        /// (at the 800 px minimum the fixed columns used to take it all).
        /// </summary>
        private void UpdateJobColumns(double tableWidth)
        {
            const double ActionsWidth = 120;   // the widest button pair, Open folder and Remove
            var shown = ViewModels.JobTableColumns.Shown(tableWidth, ActionsWidth);
            foreach (var (name, width) in ViewModels.JobTableColumns.Optional)
            {
                bool show = shown.Contains(name);
                Grid_JobTable.Resources[$"Job{name}Column"] = new GridLength(show ? width : 0);
                Grid_JobTable.Resources[$"Job{name}Visibility"] = show ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Side-by-side layouts that squeeze their fields to nothing on a narrow window (at the 800 px
        /// minimum they were about 70 px wide). Below the width a row needs, stack it instead.
        /// </summary>
        private void UpdateNarrowLayouts()
        {
            const double MinSettingsColumn = 360, MinFieldColumn = 260;

            if (Grid_PathRow != null && Panel_SaveDir != null && Panel_SaveName != null)
            {
                // Save folder and Save name side by side need room for a readable path and name.
                bool stack = Grid_PathRow.ActualWidth < 2 * MinFieldColumn + 16;
                Grid.SetColumnSpan(Panel_SaveDir, stack ? 3 : 1);
                Grid.SetColumnSpan(Panel_SaveName, stack ? 3 : 1);
                Grid.SetColumn(Panel_SaveName, stack ? 0 : 2);
                Grid.SetRow(Panel_SaveName, stack ? 1 : 0);
                Panel_SaveName.Margin = new Thickness(0, stack ? 16 : 0, 0, 0);
            }

            if (Grid_SettingsColumns != null && Panel_SettingsRight != null && Panel_SettingsLeft != null)
            {
                bool single = Grid_SettingsColumns.ActualWidth < 2 * MinSettingsColumn + 16;
                Grid.SetColumnSpan(Panel_SettingsLeft, single ? 3 : 1);
                Grid.SetColumnSpan(Panel_SettingsRight, single ? 3 : 1);
                Grid.SetColumn(Panel_SettingsRight, single ? 0 : 2);
                Grid.SetRow(Panel_SettingsRight, single ? 1 : 0);
                Panel_SettingsRight.Margin = new Thickness(0, single ? 14 : 0, 0, 0);   // the gap between cards
            }

            if (Grid_ComposeBody != null && Border_FormCard != null && Border_OptionsColumn != null)
            {
                bool stack = Grid_ComposeBody.ActualWidth < 760;
                Grid.SetRow(Border_OptionsColumn, stack ? 1 : 0);
                Grid.SetColumn(Border_OptionsColumn, stack ? 0 : 2);
                Border_OptionsColumn.Margin = stack ? new Thickness(0, 12, 0, 0) : new Thickness(0);
                Border_OptionsColumn.VerticalAlignment = stack ? VerticalAlignment.Top : VerticalAlignment.Stretch;
                var cols = Grid_ComposeBody.ColumnDefinitions;
                cols[1].Width = new GridLength(stack ? 0 : 16);
                cols[2].Width = new GridLength(stack ? 0 : 300);
                var rows = Grid_ComposeBody.RowDefinitions;
                rows[0].Height = stack ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
                rows[1].Height = stack ? GridLength.Auto : new GridLength(0);
            }
        }

        private void Button_CancelNewDownload_Click(object sender, RoutedEventArgs e)
        {
            _lastImportedUrl = null;
            if (TextBlock_ImportSummary != null)
            {
                TextBlock_ImportSummary.Text = string.Empty;
                TextBlock_ImportSummary.Visibility = Visibility.Collapsed;
            }
            NavigateTo(ShellPage.Downloads);
        }

        private void Button_HeaderTopMost_Click(object sender, RoutedEventArgs e)
        {
            CheckBox_TopMost.IsChecked = !(CheckBox_TopMost.IsChecked == true);
        }

        private void Button_HeaderTheme_Click(object sender, RoutedEventArgs e)
        {
            var nextTheme = string.Equals(Services.ThemeManager.Current, Services.ThemeManager.Dark, StringComparison.OrdinalIgnoreCase)
                ? Services.ThemeManager.Light
                : Services.ThemeManager.Dark;
            Services.MainWindowConfigMapper.RestoreComboByTag(Combo_Theme, nextTheme);
            Services.ThemeManager.Apply(nextTheme);
            UpdateHeaderThemeButtonVisuals();
        }

        private void UpdateHeaderThemeButtonVisuals()
        {
            bool isDark = string.Equals(Services.ThemeManager.Current, Services.ThemeManager.Dark, StringComparison.OrdinalIgnoreCase);
            if (Path_ThemeMoon != null)
                Path_ThemeMoon.Visibility = isDark ? Visibility.Visible : Visibility.Collapsed;
            if (Path_ThemeSun != null)
                Path_ThemeSun.Visibility = isDark ? Visibility.Collapsed : Visibility.Visible;
            if (Button_HeaderTheme != null)
            {
                var labelKey = isDark ? "Str_HeaderThemeLight" : "Str_HeaderThemeDark";
                var labelFallback = isDark ? "Switch to light theme" : "Switch to dark theme";
                var label = Services.LanguageService.Default.GetString(labelKey, labelFallback);
                Button_HeaderTheme.ToolTip = label;
                System.Windows.Automation.AutomationProperties.SetName(Button_HeaderTheme, label);
            }
        }

        private void UpdateHeaderTopMostVisuals()
        {
            bool isTopMost = CheckBox_TopMost?.IsChecked == true;
            if (Path_HeaderTopMost != null)
            {
                // Pinned: accent. Unpinned: back to IconStyle, which follows the button's Foreground.
                if (isTopMost)
                    Path_HeaderTopMost.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentBrush");
                else
                    Path_HeaderTopMost.ClearValue(System.Windows.Shapes.Shape.FillProperty);
            }
            if (Button_HeaderTopMost != null)
            {
                System.Windows.Automation.AutomationProperties.SetName(
                    Button_HeaderTopMost,
                    Services.LanguageService.Default.GetString("Str_AlwaysOnTop", "Always on Top"));
                System.Windows.Automation.AutomationProperties.SetItemStatus(
                    Button_HeaderTopMost,
                    isTopMost
                        ? Services.LanguageService.Default.GetString("Str_StateOn", "On")
                        : Services.LanguageService.Default.GetString("Str_StateOff", "Off"));
            }
        }

        private (int running, int queued) GetJobCounts()
        {
            var jobs = _jobScheduler?.Jobs;
            if (jobs == null) return (0, 0);
            return (
                jobs.Count(j => j.State == Core.Jobs.JobState.Running),
                jobs.Count(j => j.State == Core.Jobs.JobState.Queued)
            );
        }

        private (int Running, int Queued) _activeJobs;

        /// <summary>
        /// Shows how many jobs are active: "3 · 1" (running, queued) beside the Downloads label, or
        /// their sum on the icon rail. The tooltip and the accessible name spell both numbers out.
        /// </summary>
        internal void UpdateSidebarBadge(int running, int queued)
        {
            _activeJobs = (running, queued);
            TextBlock_DownloadsCount.Text = ViewModels.SidebarBadge.FormatBadgeText(running, queued);
            TextBlock_DownloadsBadge.Text = ViewModels.SidebarBadge.FormatRailText(running, queued);
            Border_DownloadsBadge.Visibility = _sidebarCompact == true && ViewModels.SidebarBadge.HasBadge(running, queued)
                ? Visibility.Visible
                : Visibility.Collapsed;

            var baseName = Services.LanguageService.Default.GetString("Str_NavDownloads", "Downloads");
            var name = ViewModels.SidebarBadge.FormatAccessibleName(baseName, running, queued);
            System.Windows.Automation.AutomationProperties.SetName(Nav_Downloads, name);
            Nav_Downloads.ToolTip = TextBlock_DownloadsCount.ToolTip = name;
        }

        private void UpdateAppTitle()
        {
            var appVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var appTitle = Services.LanguageService.Default.GetString("Str_AppTitle", "N_m3u8DL-RE GUI");
            if (appVersion != null)
            {
                var verString = $"v{appVersion.Major}.{appVersion.Minor}.{Math.Max(0, appVersion.Build)}";
                Title = $"{appTitle} {verString}";
                if (TextBlock_AppVersion != null)
                {
                    TextBlock_AppVersion.Text = verString;
                }
                if (TextBlock_SettingsGuiVersion != null)
                {
                    TextBlock_SettingsGuiVersion.Text = $"GUI {verString}";
                }
            }
            else
            {
                Title = appTitle;
                if (TextBlock_SettingsGuiVersion != null)
                {
                    TextBlock_SettingsGuiVersion.Text = "GUI";
                }
            }
        }

        private void SyncGuiLanguageCombo()
        {
            if (Combo_GuiLanguage == null) return;
            var cur = Services.LanguageService.Default.CurrentLanguage;
            foreach (ComboBoxItem item in Combo_GuiLanguage.Items)
            {
                if (item.Tag?.ToString() == cur)
                {
                    if (Combo_GuiLanguage.SelectedItem != item)
                        Combo_GuiLanguage.SelectedItem = item;
                    break;
                }
            }
        }

        private void FlashTextBox(TextBox textBox)
        {
            if (textBox == null) return;

            // Drop any earlier flash so the base colour comes from the style, not a half-animated brush.
            textBox.ClearValue(TextBox.BackgroundProperty);

            // Both colours come from the theme dictionaries (WCAG AA against the text token in
            // each theme), so there is no hardcoded fallback that could paint the box white.
            var baseBrush = textBox.Background as Media.SolidColorBrush
                ?? textBox.TryFindResource("CardBrush") as Media.SolidColorBrush;
            if (baseBrush == null || textBox.TryFindResource("FlashSuccessBrush") is not Media.SolidColorBrush flashBrush)
                return;

            var animatedBrush = new Media.SolidColorBrush(baseBrush.Color);
            textBox.Background = animatedBrush;

            // BeginAnimation on the brush itself: a Storyboard.Begin() targeting a bare brush ran
            // and completed without ever changing its colour, so the flash never showed.
            var flash = new Anim.ColorAnimation
            {
                To = flashBrush.Color,
                Duration = TimeSpan.FromMilliseconds(200),
                AutoReverse = true,
                EasingFunction = new Anim.QuadraticEase { EasingMode = Anim.EasingMode.EaseOut }
            };
            flash.Completed += (_, _) =>
            {
                // A newer flash may have replaced this brush; leave that one running.
                if (ReferenceEquals(textBox.Background, animatedBrush))
                    textBox.ClearValue(TextBox.BackgroundProperty);
            };
            animatedBrush.BeginAnimation(Media.SolidColorBrush.ColorProperty, flash);
        }

        private void TextBox_URL_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // Read URL from clipboard on double-click
            string str = InputValidation.ExtractFirstUrl(SafeGetClipboardText());
            if (str != "" && str != TextBox_URL.Text)
            {
                TextBox_URL.Text = str;
                FlashTextBox(TextBox_URL);
            }
        }


        private async void TextBox_Title_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!string.IsNullOrEmpty(TextBox_URL.Text))
                await PopulateTitleForInputAsync(TextBox_URL.Text, clearWhenUnknown: false);
        }

        /// <summary>Bumped on every applied capture so an in-flight title fetch can tell it is stale.</summary>
        private int _captureGeneration;

        private async Task PopulateTitleForInputAsync(string input, bool clearWhenUnknown)
        {
            if (string.IsNullOrWhiteSpace(input))
                return;

            if (InputValidation.IsHttpUrl(input))
            {
                var cts = BeginCancellableOperation();
                var generation = _captureGeneration;
                try
                {
                    var title = await _utilityService.GetTitleFromUrlAsync(input, cts.Token);
                    // A capture applied while this was in flight owns the title now.
                    if (generation == _captureGeneration)
                    {
                        _autoSaveName = title;
                        TextBox_Title.Text = title;
                    }
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    EndCancellableOperation(cts);
                }
                return;
            }

            if (File.Exists(input) && DropInputRules.ShouldAutoFillTitleFromFileName(input))
            {
                TextBox_Title.Text = Path.GetFileNameWithoutExtension(input);
                return;
            }

            if (clearWhenUnknown)
                TextBox_Title.Text = string.Empty;
        }

        private static bool HasFileDropData(System.Windows.DragEventArgs e)
        {
            return e.Data.GetDataPresent(DataFormats.FileDrop, false);
        }

        private static void MarkDragCopy(System.Windows.DragEventArgs e)
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        private bool TryGetFirstDroppedPath(System.Windows.DragEventArgs e, out string path)
        {
            path = string.Empty;
            if (!HasFileDropData(e))
                return false;

            var droppedPaths = _dragDropService.GetFilePaths(e.Data);
            if (droppedPaths.Length == 0 || string.IsNullOrWhiteSpace(droppedPaths[0]))
                return false;

            path = droppedPaths[0];
            return true;
        }

        internal void ShowDropOverlay(string[]? files = null)
        {
            if (Grid_DropOverlay == null)
                return;

            Grid_DropOverlay.Visibility = Visibility.Visible;
            if (TextBlock_DropHoverStatus != null)
            {
                TextBlock_DropHoverStatus.Text = ViewModels.DropOverlayFormatter.FormatHoverStatus(files, (k, f) => Localize(k, f));
            }
        }

        internal void HideDropOverlay()
        {
            if (Grid_DropOverlay != null)
                Grid_DropOverlay.Visibility = Visibility.Collapsed;
        }

        // One handler for Enter and Over: WPF raises Leave(old child), Enter(new child) and Over(new child)
        // in one pass when the pointer crosses elements, so hiding on every Leave does not flicker.
        private void Window_PreviewDragEnter(object sender, System.Windows.DragEventArgs e) => UpdateDropOverlay(e);

        private void Window_PreviewDragOver(object sender, System.Windows.DragEventArgs e) => UpdateDropOverlay(e);

        private void UpdateDropOverlay(System.Windows.DragEventArgs e)
        {
            if (!HasFileDropData(e) || IsSpecificDropTarget(e.OriginalSource as DependencyObject))
            {
                HideDropOverlay();
                return;
            }

            var paths = _dragDropService.GetFilePaths(e.Data);
            ShowDropOverlay(paths);

            // An ignored file must not show the copy cursor: the overlay and the cursor have to agree.
            if (paths.Length > 0 && DropRouter.Classify(paths[0]) != DropDestination.Ignored)
            {
                MarkDragCopy(e);
            }
            else
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
            }
        }

        private void Window_PreviewDragLeave(object sender, System.Windows.DragEventArgs e) => HideDropOverlay();

        private void Window_PreviewDrop(object sender, System.Windows.DragEventArgs e)
        {
            HideDropOverlay();

            // The Mux and Key boxes keep their own drops; only a file dropped anywhere else opens New download.
            if (!HasFileDropData(e) || IsSpecificDropTarget(e.OriginalSource as DependencyObject))
                return;

            if (!TryGetFirstDroppedPath(e, out var path))
                return;

            // Handled stops this drop from reaching a second handler; the HAR picker is modal, and a modal
            // dialog opened inside the drop callback would keep the dragging program waiting until it closes.
            e.Handled = true;
            Dispatcher.BeginInvoke(new Action(() => HandleDroppedPath(path)));
        }

        internal bool IsSpecificDropTarget(DependencyObject? source)
        {
            if (source == null)
                return false;

            return IsDescendantOf(source, TextBox_MuxJson) ||
                   IsDescendantOf(source, TextBox_Key);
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

                current = Media.VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        internal bool HandleDroppedPath(string? path)
        {
            var destination = DropRouter.Classify(path);
            if (destination == DropDestination.Ignored)
                return false;

            // The form the drop fills must be on screen first. A drop only fills it: Start is never called here.
            NavigateTo(ShellPage.NewDownload);

            if (destination == DropDestination.HarList)
            {
                ImportFromHar(path!);
                return true;
            }

            // OpenAsLink or BatchList
            // As for a paste: the form no longer shows the selected row.
            ListView_Jobs.SelectedItem = null;

            if (TextBox_URL.Text != path)
                FlashTextBox(TextBox_URL);

            TextBox_URL.Text = path!;

            if (DropInputRules.ShouldAutoFillTitleFromFileName(path))
                TextBox_Title.Text = Path.GetFileNameWithoutExtension(path);

            return true;
        }

        private void ImportFromHar(string path)
        {
            IReadOnlyList<CapturedRequest> candidates;
            try
            {
                candidates = HarStreamExtractor.ExtractFromFile(path);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ReportFormProblem(ex.Message);
                return;
            }

            if (candidates.Count == 0)
            {
                ReportFormProblem(Services.LanguageService.Default.GetString("Str_StatusHarNoStream",
                    "No stream was found in that capture. Clear the network log, press play, let it run a few seconds, then save the HAR again."));
                return;
            }

            if (candidates.Count == 1)
            {
                TryApplyCapturedRequest(candidates[0]);
                return;
            }

            var picker = new Views.StreamPickerWindow(candidates) { Owner = this };
            if (picker.ShowDialog() == true)
                TryApplyCapturedRequest(picker.Selected);
        }

        private void TextBox_MuxJson_PreviewDragEnter(object sender, System.Windows.DragEventArgs e)
        {
            if (HasFileDropData(e))
                MarkDragCopy(e);
        }

        private void TextBox_MuxJson_PreviewDragOver(object sender, System.Windows.DragEventArgs e)
        {
            if (HasFileDropData(e))
                MarkDragCopy(e);
        }

        private void TextBox_MuxJson_PreviewDrop(object sender, System.Windows.DragEventArgs e)
        {
            if (TryGetFirstDroppedPath(e, out var path) && DropInputRules.IsValidMuxImportPath(path))
            {
                MarkDragCopy(e);
                if (TextBox_MuxJson.Text != path) FlashTextBox(TextBox_MuxJson);
                TextBox_MuxJson.Text = path;
            }
        }

        private bool _isConfirmingClose;
        // Windows logoff or shutdown: a dialog here would hold the session open, so just tear down.
        private bool _sessionEnding;
        private bool _isClosing;

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isConfirmingClose)
            {
                e.Cancel = true;
                return;
            }

            if (!_sessionEnding && _jobScheduler.HasActiveJobs)
            {
                _isConfirmingClose = true;
                try
                {
                    var activeJobs = _jobScheduler.GetActiveJobs();
                    if (activeJobs.Count > 0)
                    {
                        var vm = new ViewModels.CloseConfirmationViewModel(activeJobs);
                        var dialog = new Views.CloseConfirmationWindow(vm) { Owner = this };
                        if (dialog.ShowDialog() != true)
                        {
                            e.Cancel = true;
                            return;
                        }
                    }
                }
                finally
                {
                    _isConfirmingClose = false;
                }
            }

            _isClosing = true;
            StopWatchingCaptureInbox();

            Services.LanguageService.Default.LanguageChanged -= OnLanguageChanged;

            // A run outlives this window unless it is stopped here. The downloader, the CF proxy
            // and ffmpeg are separate processes with no Job Object tying them to us, and neither
            // the per-job DownloadService instances nor the DI container reach them on exit.
            try
            {
                _jobScheduler.StopAll();
                // Pump, never block: each job's cleanup (killing the engine tree) continues on this
                // thread, so a blocking wait would let the window close with the kill still queued.
                Services.UiThreadWait.Until(_jobScheduler.WaitIdleAsync(), TimeSpan.FromMilliseconds(4000));
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Failed to stop job scheduler while closing: {ex.Message}");
            }

            _updateCts?.Cancel();

            // The CF proxy is killed through this token, not by StopDownload.
            try
            {
                _activeOperationCts?.Cancel();
            }
            catch (ObjectDisposedException) { }

            // Settings are read in Window_Loaded. A window that never loaded holds only the form
            // defaults, so saving would overwrite the user's settings with them.
            if (!IsLoaded)
                return;

            var state = Services.MainWindowConfigMapper.Capture(this);
            if (!_configService.Save("config.txt", state))
            {
                // Save reports failure precisely so it is not silent. The window is
                // about to disappear, so a dialog is the only place left to say it.
                MessageBox.Show(
                    Services.LanguageService.Default.GetString(
                        "Str_SaveOnExitFailedMsg",
                        "Your settings could not be saved. The previous saved settings are unchanged, but any changes made in this session will be lost."),
                    Services.LanguageService.Default.GetString("Str_SaveOnExitFailedTitle", "Could Not Save Settings"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            InstallUpdateOnExit();
        }

        private void OnLanguageChanged(object? sender, EventArgs e)
        {
            UpdateAppTitle();
            SyncGuiLanguageCombo();
            UpdateHeaderThemeButtonVisuals();
            UpdateHeaderTopMostVisuals();
            var (r, q) = GetJobCounts();
            UpdateSidebarBadge(r, q);
            RefreshValidationState();
            RefreshConcurrencyLimitHelp();
            SyncDependentControlStates();
            RefreshEngineState();
            RefreshDropAndBridgeHelp();
            RefreshOptionsOverview();
            RefreshFormHelp();
            RelocalizeText();
            ShowJobsSummary();
            if (Button_UpdateBadge.Visibility == Visibility.Visible)
                ShowUpdateBadge();

            if (_activeResumeJob != null)
            {
                var (title, detail) = ViewModels.ResumeBannerText.Build(_activeResumeJob, DateTimeOffset.UtcNow);
                TextBlock_ResumeTitle.Text = title;
                TextBlock_ResumeDetail.Text = detail;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _suspendParameterRefresh = true;
            try
            {
                SetCurrentDirectoryToAppBase();
                var config = _configService.Load("config.txt");
                Services.MainWindowConfigMapper.Restore(this, config);

                if (!File.Exists(TextBox_EXE.Text))
                {
                    var currentDir = Environment.CurrentDirectory;
                    if (!string.IsNullOrEmpty(currentDir))
                    {
                        var d = new DirectoryInfo(currentDir);
                        var re = d.GetFiles("N_m3u8DL-RE.exe").FirstOrDefault();
                        if (re != null) TextBox_EXE.Text = re.FullName;
                    }
                }

                var commandLineArgs = Environment.GetCommandLineArgs();
                if (commandLineArgs.Length > 1)
                {
                    var startupInput = commandLineArgs[1];
                    if (InputValidation.IsSupportedStartupInputArgument(startupInput))
                        TextBox_URL.Text = startupInput;
                    if (TextBox_URL.Text != "")
                    {
                        FlashTextBox(TextBox_URL);
                        await PopulateTitleForInputAsync(TextBox_URL.Text, clearWhenUnknown: true);
                    }
                }
                // A browser click that opened the app fills the form itself. A link from the clipboard
                // would count as text the user is editing, and keep that click waiting.
                else if (!_captureInbox.HasPending())
                {
                    string str = InputValidation.ExtractFirstUrl(SafeGetClipboardText());
                    TextBox_URL.Text = str;
                    if (TextBox_URL.Text != "")
                    {
                        FlashTextBox(TextBox_URL);
                        await PopulateTitleForInputAsync(TextBox_URL.Text, clearWhenUnknown: false);
                    }
                }
            }
            finally
            {
                ShowLoadedState();
                Views.WorkAreaFit.Apply(this);

                _ = Task.Run(() => CleanStaleTempBatchFiles());
                _ = CleanUpAfterUpdateAsync();

                if (CheckBox_AutoCheckGuiUpdate?.IsChecked == true)
                {
                    _ = CheckGuiUpdateAsync(isManual: false);
                }

                if (CheckBox_AutoCheckNReUpdate?.IsChecked == true)
                {
                    _ = CheckEngineUpdateAsync(isManual: false);
                }

                CheckForResumableJob();
            }
        }

        /// <summary>
        /// What the window shows once settings are read: validation, dependent controls, the
        /// command line, header buttons and the sidebar badge. Reads no files; the UI gallery
        /// calls it so it draws what a loaded window shows.
        /// </summary>
        internal void ShowLoadedState()
        {
            _suspendParameterRefresh = false;
            RefreshValidationState();
            SyncDependentControlStates();
            GetParameter();
            UpdateHeaderThemeButtonVisuals();
            UpdateHeaderTopMostVisuals();
            var (running, queued) = GetJobCounts();
            UpdateSidebarBadge(running, queued);
        }

        private void CheckForResumableJob()
        {
            try
            {
                var job = Services.ResumeJobStore.Default.TryFindResumable();
                if (job != null && job.ExistingBytes > 0)
                {
                    _activeResumeJob = job;
                    var (title, detail) = ViewModels.ResumeBannerText.Build(job, DateTimeOffset.UtcNow);
                    TextBlock_ResumeTitle.Text = title;
                    TextBlock_ResumeDetail.Text = detail;

                    Border_ResumeBanner.Visibility = Visibility.Visible;
                }
                else
                {
                    _activeResumeJob = null;
                    Border_ResumeBanner.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[MainWindow] CheckForResumableJob error: {ex.Message}");
                _activeResumeJob = null;
                Border_ResumeBanner.Visibility = Visibility.Collapsed;
            }
        }

        private void Button_ResumeJob_Click(object sender, RoutedEventArgs e)
        {
            if (_activeResumeJob != null)
            {
                NavigateTo(ShellPage.NewDownload);

                if (!string.IsNullOrWhiteSpace(_activeResumeJob.SaveName))
                    TextBox_Title.Text = _activeResumeJob.SaveName;
                if (!string.IsNullOrWhiteSpace(_activeResumeJob.SaveDir))
                    TextBox_WorkDir.Text = _activeResumeJob.SaveDir;

                TextBox_URL.Text = string.Empty;
                TextBox_URL.Focus();

                Border_ResumeBanner.Visibility = Visibility.Collapsed;
                SetStatus(Services.LanguageService.Default.GetString("Str_StatusResumeFreshLink", "Paste a fresh link for this video. The original link has expired — that is normal, and everything already downloaded will be kept."));
            }
        }

        private void Button_DiscardJob_Click(object sender, RoutedEventArgs e)
        {
            if (_activeResumeJob != null && !string.IsNullOrWhiteSpace(_activeResumeJob.JobId))
            {
                var folder = Services.ResumeJobStore.GetOwnedTaskDirectory(_activeResumeJob);
                var vm = new ViewModels.DiscardConfirmationViewModel(_activeResumeJob, folder);
                var dlg = new Views.DiscardConfirmationWindow(vm)
                {
                    Owner = this
                };

                if (dlg.ShowDialog() == true)
                {
                    var success = Services.ResumeJobStore.Default.Discard(_activeResumeJob.JobId);
                    if (success)
                    {
                        Border_ResumeBanner.Visibility = Visibility.Collapsed;
                        _activeResumeJob = null;
                        SetStatus(Services.LanguageService.Default.GetString("Str_StatusResumeDiscarded", "Partial download discarded."));
                        CheckForResumableJob();
                    }
                    else
                    {
                        MessageBox.Show(
                            Services.LanguageService.Default.GetString("Str_DiscardFailedMsg", "Could not delete partial files. A file may still be in use by another process."),
                            Services.LanguageService.Default.GetString("Str_DiscardFailedTitle", "Could not discard"),
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private static void SetCurrentDirectoryToAppBase()
        {
            var baseDirectory = AppContext.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(baseDirectory) && Directory.Exists(baseDirectory))
            {
                Environment.CurrentDirectory = baseDirectory;
                return;
            }

            // Fallback for legacy runtime hosts that do not provide AppContext.BaseDirectory.
            var mainModule = Process.GetCurrentProcess().MainModule;
            var legacyExecutablePath = mainModule?.FileName;
            var legacyDirectory = string.IsNullOrWhiteSpace(legacyExecutablePath)
                ? null
                : Path.GetDirectoryName(legacyExecutablePath);
            if (!string.IsNullOrWhiteSpace(legacyDirectory))
                Environment.CurrentDirectory = legacyDirectory;
        }

        private string? _lastOutputDirectory;

        private void Button_PasteCurl_Click(object sender, RoutedEventArgs e) => PasteFromClipboard();

        // The paste fills the New download form; from Downloads, show it. A failed paste stays here
        // so its message, on the status line, is not hidden behind a page change.
        private void Button_EmptyPasteCurl_Click(object sender, RoutedEventArgs e)
        {
            if (PasteFromClipboard())
                NavigateTo(ShellPage.NewDownload);
        }

        private bool PasteFromClipboard()
        {
            string clipboardText;
            try
            {
                clipboardText = Clipboard.GetText();
            }
            catch (Exception ex)
            {
                // The clipboard is a shared OS resource; another process can hold it locked.
                ReportFormProblem(Localize("Str_StatusClipboardReadFailed", "Could not read the clipboard: {0}", ex.Message));
                return false;
            }

            return ApplyCapturePayload(clipboardText);
        }

        /// <summary>
        /// Applies one capture payload — the text "Copy as cURL" produces —
        /// whether it arrived through the clipboard or from the browser
        /// extension via the native host. Returns true when something was
        /// applied.
        /// </summary>
        internal bool ApplyCapturePayload(string text)
        {
            if (TryApplyCapturedRequest(CurlCommandParser.Parse(text)))
                return true;

            if (BatchPasteHelper.LooksLikeBatchList(text))
            {
                var directives = CaptureDirectives.Parse(text);
                if (directives.TryGetValue("headers", out var headers) && !string.IsNullOrWhiteSpace(headers))
                {
                    TextBox_Headers.Text = headers;
                }
                else if (_capturedHeaders != null && TextBox_Headers.Text == _capturedHeaders)
                {
                    // Cookies of the capture before this list belong to that site, not to these links.
                    TextBox_Headers.Text = string.Empty;
                }
                if (directives.TryGetValue("save-name", out var saveName) && !string.IsNullOrWhiteSpace(saveName))
                {
                    TextBox_Title.Text = saveName;
                }

                var batchFile = BatchPasteHelper.WriteTempBatchFile(text);
                // As for a cURL: the form no longer shows the selected row.
                ListView_Jobs.SelectedItem = null;
                _lastImportedUrl = batchFile;
                TextBox_URL.Text = batchFile;

                if (TextBlock_ImportSummary != null)
                {
                    var linkCount = ViewModels.ImportSummaryFormatter.CountPastedLinks(text);
                    SetLocalizedText(TextBlock_ImportSummary, () => ViewModels.ImportSummaryFormatter.FormatBatchImport(linkCount));
                    TextBlock_ImportSummary.Visibility = Visibility.Visible;
                }

                if (directives.TryGetValue("warn", out var warn) && !string.IsNullOrWhiteSpace(warn))
                {
                    SetStatus(warn, isWarning: true);
                }
                else
                {
                    SetStatus(Localize("Str_StatusBatchImported", "Imported batch list — press Start download."));
                }
                return true;
            }

            ReportFormProblem(Localize("Str_StatusClipboardNoCapture", "Clipboard does not contain a cURL command or multi-stream batch list. In your browser extension: click 'Copy as cURL' or 'Copy as list'."));
            return false;
        }

        private void TextBox_URL_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
                return;

            var pasted = e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if (string.IsNullOrWhiteSpace(pasted))
                return;

            if (CurlCommandParser.LooksLikeCurl(pasted))
            {
                if (TryApplyCapturedRequest(CurlCommandParser.Parse(pasted)))
                    e.CancelCommand();
                return;
            }

            if (BatchPasteHelper.LooksLikeBatchList(pasted) && ApplyCapturePayload(pasted))
                e.CancelCommand();
        }

        /// <summary>
        /// Fills the URL and header fields from a capture. Returns false when there was
        /// nothing usable, so callers can report it their own way.
        /// </summary>
        internal bool TryApplyCapturedRequest(CapturedRequest? captured)
        {
            var plan = CaptureApplyPlan.From(captured);
            if (plan is null)
                return false;

            _captureGeneration++;
            // The form now holds another download, not the selected row. Resume on that row
            // must load the row again instead of running what was pasted.
            ListView_Jobs.SelectedItem = null;

            // Full state replacement (D1, fixes H2)
            _lastImportedUrl = plan.Url;
            TextBox_URL.Text = plan.Url;
            TextBox_Headers.Text = plan.HeaderLines;
            _capturedHeaders = TextBox_Headers.Text;
            TextBox_SelectVideo.Text = plan.SelectVideo;
            TextBox_SelectAudio.Text = plan.SelectAudio;
            TextBox_SelectSubtitle.Text = plan.SelectSubtitle;
            _autoSaveName = plan.SaveName;
            TextBox_Title.Text = plan.SaveName;

            // CF controls (fixes C1)
            TextBox_CFReferer.Text = plan.CfReferer;
            TextBox_CFCookie.Text = plan.CfCookie;

            // The Key, the CF bypass and the TLS profile belong to this Stream only. The
            // download starts right after a capture, so nothing may carry over from the
            // previous one. The user's proxy is a preference and is left alone.
            TextBox_Key.Text = string.Empty;
            SelectCfImpersonate(plan.CfImpersonate);

            CheckBox_BypassCF.IsChecked = plan.EnableCfBypass;

            // The browser extension's "Delete temp files" toggle travels with the capture. A
            // capture without it (pasted cURL, older extension) keeps the user's own setting.
            if (plan.DelAfterDone is bool delAfterDone)
                CheckBox_Del.IsChecked = delAfterDone;

            var kind = plan.Kind == CapturedStreamKind.Unknown
                ? "stream"
                : plan.Kind.ToString().ToUpperInvariant();

            var qualityMsg = !string.IsNullOrEmpty(plan.SelectVideo) ? Localize("Str_StatusImportedQuality", " (Quality: {0})", plan.SelectVideo) : "";

            if (TextBlock_ImportSummary != null)
            {
                SetLocalizedText(TextBlock_ImportSummary, () => ViewModels.ImportSummaryFormatter.FormatStreamImport(
                    1,
                    plan.HeaderCount,
                    plan.SelectVideo));
                TextBlock_ImportSummary.Visibility = Visibility.Visible;
            }

            if (plan.Warning != null)
            {
                SetStatus(plan.Warning, isWarning: true);
            }
            else if (plan.EnableCfBypass)
            {
                SetStatus(Localize("Str_StatusCfDetected", "Cloudflare detected — bypass mode enabled."), isWarning: true);
            }
            else
            {
                SetStatus(Localize("Str_StatusImported", "Imported {0} — 1 URL, {1} header(s){2}.", kind, plan.HeaderCount, qualityMsg));
            }
            NavigateTo(ShellPage.NewDownload);
            return true;
        }

        /// <summary>
        /// Looks up a translated UI string and applies string.Format when arguments are given.
        /// The key must be a literal so LanguageUsageParityTests can see it.
        /// </summary>
        private static string SavedStatus(Services.IDownloadService service, string saveDir) =>
            service.PartsDir is { } parts
                ? Localize("Str_StatusSavedParts", "Not merged. The parts are in {0}", parts)
                : service.MuxFailed ? Localize("Str_StatusSavedSeparately", "Not muxed. Video and sound are separate files in {0}", saveDir)
                : Localize("Str_StatusSavedTo", "Saved to {0}", saveDir);

        private static string Localize(string key, string fallback, params object[] args)
        {
            var template = Services.LanguageService.Default.GetString(key, fallback);
            return args.Length == 0 ? template : string.Format(template, args);
        }

        // Lines written from code (update checks, import summary) keep how they were built, so a
        // language switch can write them again; one that something else has changed since is left alone.
        private readonly Dictionary<TextBlock, (Func<string> Make, string Shown)> _localizedText = new();

        internal void SetLocalizedText(TextBlock block, string key, string fallback, params object[] args) =>
            SetLocalizedText(block, () => Localize(key, fallback, args));

        private void SetLocalizedText(TextBlock block, Func<string> make)
        {
            var text = make();
            _localizedText[block] = (make, text);
            block.Text = text;
        }

        private void RelocalizeText()
        {
            foreach (var (block, line) in _localizedText.ToList())
                if (block.Text == line.Shown)
                    SetLocalizedText(block, line.Make);
        }

        private void SetStatusCancelled()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(SetStatusCancelled));
                return;
            }
            SetStatus(Localize("Str_StatusCancelled", "Cancelled."));
        }

        /// <summary>Headers the last capture put in the form, to tell them from headers the user typed.</summary>
        private string? _capturedHeaders;

        /// <summary>
        /// Reports a failed paste, import or start. The status line is on the Downloads page, so
        /// the form shows the message too, until the link changes.
        /// </summary>
        internal void ReportFormProblem(string text)
        {
            SetStatus(text, isError: true);
            TextBlock_FormProblem.Text = text;
            TextBlock_FormProblem.Visibility = Visibility.Visible;
        }

        internal void SetStatus(string text, bool isError = false, bool isWarning = false)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => SetStatus(text, isError, isWarning)));
                return;
            }
            TextBlock_Status.Text = text;
            // A resource reference, so the colour follows a theme switch.
            TextBlock_Status.SetResourceReference(TextBlock.ForegroundProperty,
                isError ? "ErrorBrush" : isWarning ? "WarningBrush" : "TextSecondaryBrush");
        }

        // Each row shows its own progress and state, so the line above the list only counts them.
        // A language switch shows it too: a message from before the switch would stay in the old language.
        private void ShowJobsSummary()
        {
            var summary = ViewModels.JobsSummary.Build(_jobScheduler.Jobs.Select(j => j.State));
            SetStatus(summary.Length > 0 ? summary : Localize("Str_StatusReady", "Ready"));
        }

        private void AppendLog(string message)
        {
            TextBox_Log.AppendLine(message);
        }

        private void ResetRunState()
        {
            TextBox_Log.ClearLog();
            Button_OpenFolder.Visibility = Visibility.Collapsed;
        }

        private readonly Core.NativeBridge.CaptureInbox _captureInbox = new();

        /// <summary>Set while a capture's start is queued but has not run yet.</summary>
        private bool _captureStartPending;

        /// <summary>Button_GO_Click runs that have not finished reading the form yet.</summary>
        private int _goInFlight;

        /// <summary>
        /// Set by the capture drain just before it clicks GO for a browser capture. Nobody is
        /// at the keyboard for that run, so it must not open a dialog. Consumed at the top of
        /// Button_GO_Click.
        /// </summary>
        private bool _startingFromCapture;
        private FileSystemWatcher? _inboxWatcher;
        private bool _bridgeOn;

        /// <summary>
        /// Pulses the taskbar icon when a browser capture payload arrives while the app is in the background.
        /// </summary>
        private void FlashWindowNotification()
        {
            Services.WindowNotificationHelper.Flash(this);
        }

        private bool IsUserEditingForm()
        {
            return Core.FormEditGuard.IsEditing(new[]
            {
                (TextBox_URL.IsFocused, TextBox_URL.Text),
                (TextBox_Headers.IsFocused, TextBox_Headers.Text),
                (TextBox_Title.IsFocused, TextBox_Title.Text),
                (TextBox_Key.IsFocused, TextBox_Key.Text),
                (TextBox_Proxy.IsFocused, TextBox_Proxy.Text),
                (TextBox_WorkDir.IsFocused, TextBox_WorkDir.Text),
                (TextBox_TmpDir != null && TextBox_TmpDir.IsFocused, TextBox_TmpDir?.Text)
            });
        }

        /// <summary>
        /// Applies one queued capture and starts it.
        /// Does not overwrite the form if the user is actively editing.
        /// </summary>
        private void DrainCaptureInbox()
        {
            // Button_GO stays enabled until the queued start below runs, so on its own
            // it would let a second drain in that gap overwrite this capture's fields.
            if (_isClosing || _captureStartPending || _goInFlight > 0 || IsUserEditingForm())
                return;

            while (!_captureStartPending)
            {
                var payload = _captureInbox.TakeOldest();
                if (payload is null)
                    return;

                if (!ApplyCapturePayload(payload))
                {
                    var unreadable = Localize("Str_StatusCaptureUnreadable", "Received a capture from the browser that could not be read.");
                    SetStatus(unreadable, isWarning: true);
                    // The inbox file is gone, so the row is what tells the user to send it again.
                    var row = FailedCaptureRow("capture-unreadable-", Core.Jobs.JobKind.Engine,
                        Localize("Str_JobUnreadableCapture", "Browser capture"), Localize("Str_Error", "Error"), unreadable);
                    row.Resume = Core.Jobs.JobResume.None;
                    EnqueueDownloadJob(row);
                    continue;
                }

                SetStatus(Localize("Str_StatusCaptureStarting", "Received from browser — starting download…"));
                FlashWindowNotification();

                // Queued rather than called: a drain triggered from a finally block
                // would otherwise re-enter the download handler it is unwinding.
                _captureStartPending = true;
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (_isClosing) return;
                        _captureStartPending = false;
                        _startingFromCapture = true;
                        Button_GO_Click(Button_GO, new RoutedEventArgs());
                    }),
                    DispatcherPriority.Background);
                break;
            }
        }

        private void StartWatchingCaptureInbox()
        {
            try
            {
                Directory.CreateDirectory(_captureInbox.Directory);

                // ponytail: FileSystemWatcher can drop events under load. The
                // startup drain below and the drain on every download
                // completion are the recovery path; add polling only if a
                // dropped event is ever actually observed.
                _inboxWatcher = new FileSystemWatcher(_captureInbox.Directory, "*.json")
                {
                    NotifyFilter = NotifyFilters.FileName,
                    EnableRaisingEvents = true
                };

                void ScheduleDrain(object sender, FileSystemEventArgs e) =>
                    Dispatcher.BeginInvoke(new Action(DrainCaptureInbox), DispatcherPriority.Background);

                _inboxWatcher.Created += ScheduleDrain;
                _inboxWatcher.Renamed += ScheduleDrain;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Capture inbox watcher unavailable: {ex.Message}");
            }

            // The Stream Bridge cards claim the app is listening, so show them only when it is.
            ShowStreamBridge(_inboxWatcher is { EnableRaisingEvents: true });

            DrainCaptureInbox();
        }

        private void StopWatchingCaptureInbox()
        {
            var watcher = _inboxWatcher;
            _inboxWatcher = null;
            if (watcher == null) return;

            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Failed to stop capture inbox watcher: {ex.Message}");
            }
        }

        /// <summary>Shows or hides the Stream Bridge cards, and words the text that mentions it to match.</summary>
        internal void ShowStreamBridge(bool on)
        {
            _bridgeOn = on;
            var bridge = on ? Visibility.Visible : Visibility.Collapsed;
            Border_StreamBridge.Visibility = bridge;
            Grid_SettingsStreamBridge.Visibility = bridge;
            TextBlock_SettingsStreamBridgeDesc.Visibility = bridge;
            RefreshDropAndBridgeHelp();
            RefreshSetupCheck();
        }

        private void ToggleButton_Log_Changed(object sender, RoutedEventArgs e)
        {
            if (Border_OutputViewer == null) return;
            bool show = ToggleButton_Log.IsChecked == true;
            if (show)
            {
                Border_OutputViewer.Visibility = Visibility.Visible;
                if (ListView_Jobs?.SelectedItem is ViewModels.JobRowViewModel selected)
                {
                    _viewerViewModel.SelectJob(selected.Job);
                }
                UpdateCollapseVisuals();
                UpdateOutputViewerTabVisuals();
            }
            else
            {
                Border_OutputViewer.Visibility = Visibility.Collapsed;
            }
        }

        private void Button_OutputTabLog_Click(object sender, RoutedEventArgs e)
        {
            _viewerViewModel.SelectTab(ViewModels.OutputViewerTab.Log);
            UpdateOutputViewerTabVisuals();
        }

        private void Button_OutputTabCommand_Click(object sender, RoutedEventArgs e)
        {
            _viewerViewModel.SelectTab(ViewModels.OutputViewerTab.Command);
            UpdateOutputViewerTabVisuals();
        }

        private void UpdateOutputViewerTabVisuals()
        {
            if (Button_OutputTabLog == null || Button_OutputTabCommand == null ||
                TextBox_Log == null || Border_CommandViewer == null || Button_ClearOutput == null)
            {
                return;
            }

            if (_viewerViewModel.IsLogTab)
            {
                TextBox_Log.Visibility = Visibility.Visible;
                Border_CommandViewer.Visibility = Visibility.Collapsed;
                Button_ClearOutput.IsEnabled = true;
                Button_OutputTabLog.FontWeight = FontWeights.SemiBold;
                Button_OutputTabLog.SetResourceReference(ForegroundProperty, "InkBrush");
                Button_OutputTabCommand.FontWeight = FontWeights.Normal;
                Button_OutputTabCommand.SetResourceReference(ForegroundProperty, "InkMutedBrush");
                Button_CopyOutput.SetResourceReference(ToolTipProperty, "Str_CopyLog");
                if (TextBlock_CopyOutputLabel != null)
                {
                    TextBlock_CopyOutputLabel.SetResourceReference(TextBlock.TextProperty, "Str_CopyLog");
                }
            }
            else
            {
                TextBox_Log.Visibility = Visibility.Collapsed;
                Border_CommandViewer.Visibility = Visibility.Visible;
                Button_ClearOutput.IsEnabled = false;
                Button_OutputTabLog.FontWeight = FontWeights.Normal;
                Button_OutputTabLog.SetResourceReference(ForegroundProperty, "InkMutedBrush");
                Button_OutputTabCommand.FontWeight = FontWeights.SemiBold;
                Button_OutputTabCommand.SetResourceReference(ForegroundProperty, "InkBrush");
                Button_CopyOutput.SetResourceReference(ToolTipProperty, "Str_CopyOutputCommand");
                if (TextBlock_CopyOutputLabel != null)
                {
                    TextBlock_CopyOutputLabel.SetResourceReference(TextBlock.TextProperty, "Str_CopyOutputCommand");
                }
                TextBox_JobCommand.Text = _viewerViewModel.CommandText;
            }
        }

        private void Button_CopyOutput_Click(object sender, RoutedEventArgs e)
        {
            var text = _viewerViewModel.GetTextToCopy(TextBox_Log.GetText());
            if (!string.IsNullOrEmpty(text))
            {
                try
                {
                    Clipboard.SetText(text);
                }
                catch (System.Runtime.InteropServices.ExternalException ex)
                {
                    SetStatus(Localize("Str_StatusClipboardWriteFailed", "Could not copy to the clipboard: {0}", ex.Message), isError: true);
                }
            }
        }

        private void Button_ClearOutput_Click(object sender, RoutedEventArgs e)
        {
            // The lines stay counted as shown, so the next one does not bring them all back.
            TextBox_Log.ClearLog();
        }

        private void Button_CollapseOutput_Click(object sender, RoutedEventArgs e)
        {
            _viewerViewModel.ToggleCollapse();
            UpdateCollapseVisuals();
        }

        private void UpdateCollapseVisuals()
        {
            if (Grid_OutputContent == null || Path_CollapseGlyph == null || Button_CollapseOutput == null) return;
            Grid_OutputContent.Visibility = _viewerViewModel.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
            Path_CollapseGlyph.Data = (Media.Geometry)FindResource(_viewerViewModel.CollapseIconKey);
            Button_CollapseOutput.SetResourceReference(ToolTipProperty, _viewerViewModel.IsCollapsed ? "Str_ExpandOutput" : "Str_CollapseOutput");
            Button_CollapseOutput.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, _viewerViewModel.IsCollapsed ? "Str_ExpandOutput" : "Str_CollapseOutput");
        }

        private void Button_OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_lastOutputDirectory) && Directory.Exists(_lastOutputDirectory))
                StartShellTarget(_lastOutputDirectory);
        }

        private async void Button_GO_Click(object sender, RoutedEventArgs e)
        {
            // Read and cleared before any asynchronous work so a stale flag can never leak into a later manual run.
            var unattended = _startingFromCapture;
            _startingFromCapture = false;

            if (_isClosing)
            {
                return;
            }

            if (!unattended && !Button_GO.IsEnabled)
            {
                return;
            }

            // Alt+S and Alt+G work on every page. Started from Downloads or Settings they would
            // run a form the user cannot see, so show the form first and start on the next press.
            if (!unattended && CurrentPage != ShellPage.NewDownload)
            {
                NavigateTo(ShellPage.NewDownload);
                return;
            }

            await RunStartAsync(unattended);
        }

        /// <returns>The job the start queued, or null when it queued none.</returns>
        private async Task<Core.Jobs.DownloadJob?> RunStartAsync(bool unattended)
        {
            // Abyss, batch and Cloudflare runs read the form after an await. Counting the run
            // keeps DrainCaptureInbox from overwriting those fields with the next capture.
            _goInFlight++;
            try
            {
                return await StartFromFormAsync(unattended);
            }
            finally
            {
                _goInFlight--;
                DrainCaptureInbox();
            }
        }

        private async Task<Core.Jobs.DownloadJob?> StartFromFormAsync(bool unattended)
        {
            // Convert hex key to base64 if applicable
            if (!string.IsNullOrWhiteSpace(TextBox_Key.Text))
            {
                string rawKey = TextBox_Key.Text.Trim();
                if (rawKey.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string hex = rawKey.Substring(2).Replace("-", "").Replace(" ", "");
                        TextBox_Key.Text = Convert.ToBase64String(Convert.FromHexString(hex));
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine($"Key conversion failed (invalid hex format): {ex.Message}");
                        ReportStartProblem(unattended,
                            Services.LanguageService.Default.GetString("Str_InvalidHexKey", "The key is not valid hex. Check it and try again."),
                            Services.LanguageService.Default.GetString("Str_Error", "Error"),
                            MessageBoxImage.Error);
                        return null;
                    }
                }
                else
                {
                    string hex = rawKey.Replace("-", "").Replace(" ", "");
                    if (hex.Length > 0 && hex.Length % 2 == 0 && Regex.IsMatch(hex, @"\A\b[0-9a-fA-F]+\b\Z") && !rawKey.Contains(':') && !rawKey.EndsWith("="))
                    {
                        try
                        {
                            TextBox_Key.Text = Convert.ToBase64String(Convert.FromHexString(hex));
                        }
                        catch (Exception ex)
                        {
                            Trace.WriteLine($"Key conversion failed: {ex.Message}");
                            ReportStartProblem(unattended,
                                Services.LanguageService.Default.GetString("Str_InvalidHexKey", "The key is not valid hex. Check it and try again."),
                                Services.LanguageService.Default.GetString("Str_Error", "Error"),
                                MessageBoxImage.Error);
                            return null;
                        }
                    }
                }
            }
            // Skip the N_m3u8DL-RE.exe check when using Cloudflare bypass (Python m3u8_cf_bypass.py is used instead)
            if (CheckBox_BypassCF?.IsChecked != true && !File.Exists(TextBox_EXE.Text))
            {
                ReportStartProblem(unattended,
                    Services.LanguageService.Default.GetString("Str_DownloaderNotFoundMsg", "N_m3u8DL-RE.exe was not found.\n\nSet its path on the Download tab, or right-click the Executable field and choose Get Downloader."),
                    Services.LanguageService.Default.GetString("Str_DownloaderNotFoundTitle", "Engine not found"),
                    MessageBoxImage.Warning);
                return null;
            }
            if (string.IsNullOrWhiteSpace(TextBox_URL.Text))
            {
                if (unattended)
                {
                    ReportStartProblem(unattended, ViewModels.NewDownloadValidation.ValidateLink(TextBox_URL.Text) ?? string.Empty, Localize("Str_Error", "Error"), MessageBoxImage.Warning);
                    return null;
                }
                // Alt+S works in the options view too, and Resume on the Downloads page:
                // the error must land where the user can see it. NavigateTo shows the form.
                NavigateTo(ShellPage.NewDownload);
                ShowFieldError(TextBox_URL, TextBlock_URLError, ViewModels.NewDownloadValidation.ValidateLink(TextBox_URL.Text));
                return null;
            }
            if (!InputValidation.IsValidProxy(TextBox_Proxy.Text))
            {
                ReportStartProblem(unattended,
                    Services.LanguageService.Default.GetString("Str_InvalidProxyMsg", "Proxy must start with http:// or socks5://."),
                    Services.LanguageService.Default.GetString("Str_InvalidProxyTitle", "Check the proxy"),
                    MessageBoxImage.Warning);
                return null;
            }
            if (!InputValidation.IsValidVodPartIds(TextBox_VodDropParts?.Text))
            {
                ReportStartProblem(unattended,
                    Services.LanguageService.Default.GetString("Str_InvalidVodPartsMsg", "Drop parts takes part numbers and ranges, such as 0,2-4."),
                    Services.LanguageService.Default.GetString("Str_InvalidVodPartsTitle", "Check Drop parts"),
                    MessageBoxImage.Warning);
                return null;
            }
            var catchupError = ViewModels.NewDownloadValidation.ValidateLiveCatchup(TextBox_LiveCatchup?.Text);
            if (catchupError != null)
            {
                if (unattended)
                {
                    ReportStartProblem(unattended, catchupError, Localize("Str_Error", "Error"), MessageBoxImage.Warning);
                    return null;
                }
                // NavigateTo resets to the form, so it must run before the options view is shown.
                if (CurrentPage != ShellPage.NewDownload)
                    NavigateTo(ShellPage.NewDownload);
                ShowOptionsView(ViewModels.OptionSection.Live);
                TabControl_Main.UpdateLayout();
                ShowFieldError(TextBox_LiveCatchup!, TextBlock_LiveCatchupError, catchupError);
                return null;
            }

            var conflictSaveDir = OptionValueNormalizer.NormalizeSaveDir(TextBox_WorkDir.Text);
            var conflictSaveName = _utilityService.GetValidFileName(TextBox_Title.Text);
            string TmpDirFor(string name) => ResumePaths.ResolveTmpDir(
                TextBox_TmpDir?.Text,
                _activeResumeJob?.TmpDir,
                _activeResumeJob?.SaveName,
                conflictSaveDir,
                name,
                TextBox_URL.Text);
            var conflictTmpDir = TmpDirFor(conflictSaveName);

            // Nobody answers a "name already in use" dialog for a capture: a second batch from
            // the same page sends the same names again, so take the next free one instead.
            // An untitled Cloudflare capture still saves under a name (output.mp4), so it
            // takes the next free one too.
            var renameFrom = conflictSaveName.Length == 0 && FormStartKind() == Core.Jobs.JobKind.Cloudflare
                ? Path.GetFileNameWithoutExtension(GetCfOutputFileName())
                : conflictSaveName;
            if (unattended && !string.IsNullOrEmpty(renameFrom))
            {
                var freeName = Core.Jobs.JobConflictChecker.FreeSaveName(_jobScheduler.Jobs, conflictSaveDir, renameFrom, TmpDirFor);
                if (freeName != renameFrom)
                {
                    TextBox_Title.Text = freeName;
                    conflictSaveName = freeName;
                    conflictTmpDir = TmpDirFor(conflictSaveName);
                }
            }

            if (CheckAndShowJobConflict(conflictSaveDir, conflictSaveName, conflictTmpDir, unattended))
            {
                return null;
            }

            // Abyss / Hydrax native download mode
            if (AbyssMetadataFetcher.IsAbyssUrl(TextBox_URL.Text))
            {
                return await StartAbyssDownloadAsync(TextBox_URL.Text, unattended);
            }

            // Batch download mode
            if (_batchScriptService.IsBatchInput(TextBox_URL.Text))
            {
                Services.BatchScriptBuildResult? result = null;
                var batchForm = ReadStartForm();
                var batchArgs = BatchItemArgsFromForm();
                var buildCts = BeginCancellableOperation();
                try
                {
                    Button_GO.SetResourceReference(ContentControl.ContentProperty, "Str_Working");
                    var token = buildCts.Token;
                    result = await _batchScriptService.BuildScriptAsync(
                        inputPath: batchForm.Url,
                        exePath: TextBox_EXE.Text,
                        resolveTitleAsync: url => _utilityService.GetTitleFromUrlAsync(url, token),
                        buildArgsForInput: batchArgs,
                        cancellationToken: token);

                    _batchScriptService.SaveScript(result.FilePath, result.Content);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                catch (Exception ex)
                {
                    ReportStartProblem(unattended,
                        ex.Message,
                        Services.LanguageService.Default.GetString("Str_BatchBuildFailedTitle", "Batch build failed"),
                        MessageBoxImage.Error,
                        batchForm);
                    return null;
                }
                finally
                {
                    EndCancellableOperation(buildCts);
                    Button_GO.SetResourceReference(ContentControl.ContentProperty, "Str_Download");
                }

                if (result != null)
                {
                    var saveDir = batchForm.Options.SaveDir ?? Environment.CurrentDirectory;
                    var batchFileName = Path.GetFileName(batchForm.Url);
                    var displayName = string.IsNullOrWhiteSpace(batchFileName) ? "Batch" : batchFileName;
                    var jobId = CfCommandBuilder.ComputeJobId(result.FilePath, "batch");
                    var scriptPath = result.FilePath;
                    var downloadService = _downloadServiceFactory();

                    Core.Jobs.DownloadJob batchJob = null!;
                    batchJob = new Core.Jobs.DownloadJob(
                        id: jobId,
                        kind: Core.Jobs.JobKind.Batch,
                        displayName: displayName,
                        saveDir: saveDir,
                        run: async (job, cancellationToken) =>
                        {
                            job.SetStatus(Localize("Str_StatusRunningBatch", "Running batch…"));

                            var batchProgress = CreateJobProgressReporter(job);
                            var batchLog = CreateJobLogReporter(job);

                            try
                            {
                                var batchOk = await downloadService.StartProcessAsync(
                                    scriptPath, string.Empty, batchLog, batchProgress, cancellationToken);

                                if (batchOk)
                                {
                                    job.ReportProgress(100);
                                    var statusFmt = Services.LanguageService.Default.GetString("Str_StatusBatchDone", "Batch finished. Saved to {0}");
                                    job.SetStatus(string.Format(statusFmt, saveDir));
                                    return Core.Jobs.JobOutcome.Succeeded;
                                }
                                else if (cancellationToken.IsCancellationRequested)
                                {
                                    job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                                    return Core.Jobs.JobOutcome.Cancelled;
                                }
                                else
                                {
                                    job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusBatchFailed", "Batch failed — open the Log for details."));
                                    return Core.Jobs.JobOutcome.Failed;
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                                return Core.Jobs.JobOutcome.Cancelled;
                            }
                            catch (Exception ex)
                            {
                                job.AppendLog($"Batch error: {ex.Message}");
                                job.SetStatus(Localize("Str_StatusBatchError", "Batch error: {0}", ex.Message));
                                return Core.Jobs.JobOutcome.Failed;
                            }
                            finally
                            {
                                try
                                {
                                    if (File.Exists(scriptPath))
                                        File.Delete(scriptPath);
                                }
                                catch (Exception ex)
                                {
                                    Trace.WriteLine($"Failed to delete temp batch file '{scriptPath}': {ex.Message}");
                                }
                            }
                        });

                    return EnqueueDownloadJob(batchJob, unattended, batchForm) ? batchJob : null;
                }
                return null;
            }
            else if (CheckBox_BypassCF?.IsChecked == true)
            {
                return await StartCloudflareDownloadAsync(unattended);
            }
            else
            {
                var argsForPreview = BuildArgsRE();
                TextBox_Parameter.Text = argsForPreview;

                var options = BuildDownloadOptions();
                var job = CreateEngineDownloadJob(options, argsForPreview);
                return EnqueueDownloadJob(job, unattended) ? job : null;
            }
        }

        private Core.Jobs.DownloadJob CreateEngineDownloadJob(DownloadOptions options, string? command = null)
        {
            var saveDir = string.IsNullOrWhiteSpace(options.SaveDir)
                ? Environment.CurrentDirectory
                : options.SaveDir;
            var saveName = options.SaveName ?? string.Empty;
            var displayName = string.IsNullOrWhiteSpace(saveName) ? options.Input : saveName;
            var jobId = CfCommandBuilder.ComputeJobId(options.Input, saveName);

            var downloadService = _downloadServiceFactory();

            Core.Jobs.DownloadJob job = null!;
            job = new Core.Jobs.DownloadJob(
                id: jobId,
                kind: Core.Jobs.JobKind.Engine,
                displayName: displayName ?? jobId,
                run: async (j, cancellationToken) =>
                {
                    var progress = CreateJobProgressReporter(j);
                    var log = CreateJobLogReporter(j);

                    Services.ResumeJobStore.Default.Begin(
                        options.Input,
                        options.SaveName ?? string.Empty,
                        options.SaveDir ?? string.Empty,
                        options.TmpDir ?? string.Empty,
                        jobId: j.Id);

                    try
                    {
                        var succeeded = await downloadService.StartDownloadAsync(options, progress, log, cancellationToken);
                        if (succeeded)
                        {
                            Services.ResumeJobStore.Default.Complete(jobId: j.Id);
                            if (_activeResumeJob?.JobId == j.Id)
                            {
                                _activeResumeJob = null;
                                Dispatcher.InvokeAsync(CheckForResumableJob);
                            }
                            j.ReportProgress(100);
                            j.SetStatus(SavedStatus(downloadService, saveDir));
                            return Core.Jobs.JobOutcome.Succeeded;
                        }
                        else if (cancellationToken.IsCancellationRequested)
                        {
                            j.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                            return Core.Jobs.JobOutcome.Cancelled;
                        }
                        else
                        {
                            j.SetStatus(Services.LanguageService.Default.GetString("Str_StatusDownloadFailed", "Download failed — open the Log for details."));
                            return Core.Jobs.JobOutcome.Failed;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        j.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                        return Core.Jobs.JobOutcome.Cancelled;
                    }
                    catch (Exception ex)
                    {
                        j.AppendLog($"Download error: {ex.Message}");
                        j.SetStatus(ex.Message);
                        return Core.Jobs.JobOutcome.Failed;
                    }
                },
                saveDir: saveDir,
                saveName: saveName,
                tmpDir: options.TmpDir)
            {
                Options = options,
                Command = command
            };

            return job;
        }

        private void Button_Stop_Click(object sender, RoutedEventArgs e)
        {
            Button_Stop.IsEnabled = false;

            if (ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel selected && selected.CanStop)
            {
                _jobScheduler.Stop(selected.Id);
            }
            else
            {
                var activeJob = _jobScheduler.Jobs.FirstOrDefault(j => j.State is Core.Jobs.JobState.Running or Core.Jobs.JobState.Queued);
                if (activeJob != null)
                {
                    _jobScheduler.Stop(activeJob.Id);
                }
            }

            var cts = _activeOperationCts;
            if (cts != null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        private void Button_CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(TextBox_Parameter?.Text))
            {
                try
                {
                    Clipboard.SetText(TextBox_Parameter.Text);
                    FlashTextBox(TextBox_Parameter);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"Failed to copy command: {ex.Message}");
                }
            }
        }

        private void TextBox_URL_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Button_GO.IsEnabled)
                Button_GO.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        private void TextBox_Title_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Button_GO.IsEnabled)
                Button_GO.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }


        // Moves one field between its Network-tab home and the essentials area. The Network label
        // (or the whole item) goes with it, so the tab is not left with a caption and nothing beside it.
        private static void SwitchHosting(System.Windows.Controls.ContentControl? heroHost, System.Windows.Controls.ContentControl? networkHost, System.Windows.UIElement? networkLabel, System.Windows.UIElement? control, bool toHero)
        {
            if (heroHost == null || networkHost == null || control == null) return;
            if (networkLabel != null)
                networkLabel.Visibility = toHero ? Visibility.Collapsed : Visibility.Visible;
            networkHost.Visibility = toHero ? Visibility.Collapsed : Visibility.Visible;   // an empty host still takes its margin
            var targetHost = toHero ? heroHost : networkHost;
            var otherHost = toHero ? networkHost : heroHost;

            if (!ReferenceEquals(targetHost.Content, control))
            {
                otherHost.Content = null;
                targetHost.Content = control;
            }
        }

        private void Button_FixEngineMissing_Click(object sender, RoutedEventArgs e)
        {
            NavigateTo(ShellPage.Settings);
        }

        private void RefreshEngineState()
        {
            var err = ViewModels.SettingsPathValidation.ValidateEnginePath(TextBox_EXE?.Text);
            var hasEngine = err == null;

            if (Button_GO != null)
            {
                var bypassCf = CheckBox_BypassCF?.IsChecked == true;
                if (bypassCf)
                {
                    Button_GO.IsEnabled = true;
                    if (Panel_EngineMissing != null)
                        Panel_EngineMissing.Visibility = Visibility.Collapsed;
                    if (TextBlock_EngineMissingReason != null)
                        TextBlock_EngineMissingReason.Text = string.Empty;
                }
                else if (!hasEngine)
                {
                    Button_GO.IsEnabled = false;
                    if (TextBlock_EngineMissingReason != null)
                        TextBlock_EngineMissingReason.Text = err;
                    if (Panel_EngineMissing != null)
                        Panel_EngineMissing.Visibility = Visibility.Visible;
                }
                else
                {
                    Button_GO.IsEnabled = true;
                    if (TextBlock_EngineMissingReason != null)
                        TextBlock_EngineMissingReason.Text = string.Empty;
                    if (Panel_EngineMissing != null)
                        Panel_EngineMissing.Visibility = Visibility.Collapsed;
                }
            }

            if (Button_NewDownload != null)
                Button_NewDownload.IsEnabled = hasEngine;
            if (Button_EmptyNewDownload != null)
                Button_EmptyNewDownload.IsEnabled = hasEngine;

            if (TextBlock_FirstRunTitle != null)
            {
                TextBlock_FirstRunTitle.SetResourceReference(
                    TextBlock.TextProperty,
                    hasEngine ? "Str_FirstRunReadyTitle" : "Str_FirstRunNoEngineTitle");
                TextBlock_FirstRunTitle.SetResourceReference(
                    System.Windows.Automation.AutomationProperties.NameProperty,
                    hasEngine ? "Str_FirstRunReadyTitle" : "Str_FirstRunNoEngineTitle");
            }

            if (Panel_EmptyEngineMissing != null)
                Panel_EmptyEngineMissing.Visibility = hasEngine ? Visibility.Collapsed : Visibility.Visible;
            RefreshDropAndBridgeHelp();
            if (TextBlock_EmptyEngineMissingReason != null)
            {
                TextBlock_EmptyEngineMissingReason.Text = err ?? string.Empty;
            }

            if (Button_CheckTools != null)
            {
                Button_CheckTools.IsEnabled = hasEngine;
                Button_CheckTools.ToolTip = hasEngine
                    ? Localize("Str_CheckDoctorNowTooltip", "Run Tool Check to inspect dependencies and engine versions")
                    : Localize("Str_CheckToolsDisabledTooltip", "Tool Check requires N_m3u8DL-RE.exe");
            }

            RefreshSetupCheck();
        }

        private void UpdateJobListVisibility()
        {
            var hasJobs = _jobRows.Count > 0;
            if (Grid_JobTable != null)
                Grid_JobTable.Visibility = hasJobs ? Visibility.Visible : Visibility.Collapsed;
            if (Grid_FirstRun != null)
                Grid_FirstRun.Visibility = hasJobs ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RefreshDropAndBridgeHelp()
        {
            if (TextBlock_EmptyDropHelp != null)
            {
                var isBridgeOn = _bridgeOn;
                var hasEngine = ViewModels.SettingsPathValidation.ValidateEnginePath(TextBox_EXE?.Text) == null;
                TextBlock_EmptyDropHelp.Text = ViewModels.SetupCheckRowBuilder.FormatDropAndBridgeHelp(isBridgeOn, hasEngine);
            }
        }

        private void RefreshSetupCheck()
        {
            if (ItemsControl_SetupRows == null) return;
            var isEnginePresent = ViewModels.SettingsPathValidation.ValidateEnginePath(TextBox_EXE?.Text) == null;
            var isFFmpegPresent = ViewModels.SettingsPathValidation.ValidateFFmpegPath(TextBox_FFmpegPath?.Text) == null;
            var isBridgeOn = _bridgeOn;
            // A Tool Check result describes the engine that was checked; after the path changes it is stale.
            var doctor = string.Equals(_lastDoctorEnginePath, TextBox_EXE?.Text, StringComparison.OrdinalIgnoreCase)
                ? _lastDoctorResult
                : null;
            ItemsControl_SetupRows.ItemsSource = ViewModels.SetupCheckRowBuilder.BuildRows(
                isEnginePresent,
                isFFmpegPresent,
                isBridgeOn,
                doctor);
        }
        private void SetTopMost(object sender, RoutedEventArgs e)
        {
            Topmost = CheckBox_TopMost.IsChecked == true;
            UpdateHeaderTopMostVisuals();
        }

        private void Menu_GetDownloader(object sender, RoutedEventArgs e)
        {
            StartShellTarget("https://github.com/nilaoda/N_m3u8DL-RE/releases");
        }

        private static void StartShellTarget(string targetPath)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = targetPath,
                    UseShellExecute = true
                };
                using var process = Process.Start(startInfo);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Trace.WriteLine($"Failed to open target '{targetPath}': {ex.Message}");
            }
        }

        /// <summary>
        /// Native C# downloader for Abyss/Hydrax video streams (abysscdn.com, playhydrax.com, short.ink, etc.).
        /// Automatically parses metadata, selects optimal quality, downloads fragmented chunks, and reassembles into MP4.
        /// </summary>
        private async Task<Core.Jobs.DownloadJob?> StartAbyssDownloadAsync(string url, bool unattended)
        {
            var cts = BeginCancellableOperation();

            // Snapshot every form value before the first await: the form is free for the next
            // job (or capture) while this one fetches metadata, and the selected job row, not
            // this job, owns the shared log box and the open-folder target.
            var saveDir = OptionValueNormalizer.NormalizeSaveDir(TextBox_WorkDir.Text)
                          ?? Environment.CurrentDirectory;
            var rawTitle = TextBox_Title.Text;
            var headersText = TextBox_Headers?.Text;
            var startForm = ReadStartForm();
            var preLog = new List<string>
            {
                $"{DateTime.Now:HH:mm:ss.fff} INFO : Abyss/Hydrax video stream detected: {url}"
            };

            SetStatus(Localize("Str_StatusAbyssFetching", "Fetching Abyss/Hydrax video metadata…"));

            try
            {
                var customHeaders = HeaderParser.Parse(headersText);
                if (customHeaders.TryGetValue("Referer", out var refererVal))
                {
                    preLog.Add($"{DateTime.Now:HH:mm:ss.fff} INFO : Custom Referer: {refererVal}");
                }

                var mp4 = await AbyssMetadataFetcher.FetchMetadataAsync(url, customHeaders: customHeaders, httpClient: _abyssHttpClient, cancellationToken: cts.Token);
                if (mp4.Sources == null || mp4.Sources.Count == 0)
                {
                    throw new InvalidOperationException("No downloadable video streams found in Abyss metadata.");
                }

                // Largest first. A person starting the download picks a quality when there is a
                // choice; an unattended capture run takes the largest.
                var ranked = AbyssSourceChoice.Ranked(mp4.Sources);
                var source = ranked[0];
                if (ranked.Count > 1 && !unattended)
                {
                    var picker = new Views.AbyssQualityWindow(ranked) { Owner = this };
                    if (picker.ShowDialog() != true || picker.Selected is null)
                    {
                        SetStatusCancelled();
                        return null;
                    }
                    source = picker.Selected;
                }

                var titleClean = _utilityService.GetValidFileName(rawTitle);
                if (string.IsNullOrWhiteSpace(titleClean))
                    titleClean = $"abyss_{mp4.Slug}_{source.Label}";
                if (!titleClean.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                    titleClean += ".mp4";

                string outputPath = Path.Combine(saveDir, titleClean);
                var jobId = $"abyss_{mp4.Slug}_{source.Label}";

                if (CheckAndShowJobConflict(saveDir, titleClean, null, unattended, startForm))
                {
                    return null;
                }

                Core.Jobs.DownloadJob abyssJob = null!;
                abyssJob = new Core.Jobs.DownloadJob(
                    id: jobId,
                    kind: Core.Jobs.JobKind.Abyss,
                    displayName: titleClean,
                    saveDir: saveDir,
                    saveName: titleClean,
                    run: async (job, cancellationToken) =>
                    {
                        foreach (var line in preLog)
                            job.AppendLog(line);
                        job.AppendLog($"{DateTime.Now:HH:mm:ss.fff} INFO : Video: {mp4.Slug} | Quality: {source.Label} | Size: {source.Size / (1024.0 * 1024.0):F1} MB | Codec: {source.Codec}");
                        job.AppendLog($"{DateTime.Now:HH:mm:ss.fff} INFO : Output file: {outputPath}");
                        job.SetStatus(Localize("Str_StatusAbyssSource", "Downloading Abyss stream: {0}…", source.Label));

                        using var abyssService = new AbyssDownloadService();
                        var progress = new Progress<AbyssDownloadProgress>(p =>
                        {
                            job.ReportProgress((int)p.Percentage);
                            job.SetStatus(Localize("Str_StatusAbyssProgress", "Downloading Abyss: {0}", p));
                            Dispatcher.InvokeAsync(OnSchedulerChanged);
                        });

                        var logAction = CreateJobLogReporter(job);

                        try
                        {
                            await abyssService.DownloadAsync(
                                mp4,
                                source,
                                outputPath,
                                customHeaders: customHeaders,
                                connections: 8,
                                progress: progress,
                                log: logAction,
                                cancellationToken: cancellationToken);

                            job.ReportProgress(100);
                            job.SetStatus(Localize("Str_StatusSavedTo", "Saved to {0}", outputPath));
                            return Core.Jobs.JobOutcome.Succeeded;
                        }
                        catch (OperationCanceledException)
                        {
                            job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusStopped", "Download stopped by user."));
                            job.AppendLog($"{DateTime.Now:HH:mm:ss.fff} WARN : Download cancelled by user.");
                            return Core.Jobs.JobOutcome.Cancelled;
                        }
                        catch (Exception ex)
                        {
                            job.SetStatus(Localize("Str_StatusDownloadError", "Download error: {0}", ex.Message));
                            job.AppendLog($"{DateTime.Now:HH:mm:ss.fff} ERROR : {ex.Message}");
                            return Core.Jobs.JobOutcome.Failed;
                        }
                    });

                abyssJob.Command = $"Abyss: {source.Label} -> {titleClean}";
                abyssJob.Options = new DownloadOptions
                {
                    Input = source.Url,
                    SaveDir = saveDir,
                    SaveName = titleClean
                };

                return EnqueueDownloadJob(abyssJob, unattended, startForm) ? abyssJob : null;
            }
            // Only the Cancel button cancels: an HttpClient timeout also throws
            // OperationCanceledException, and that one is a start problem.
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                SetStatusCancelled();
            }
            catch (Exception ex)
            {
                ReportFormProblem(Localize("Str_StatusDownloadError", "Download error: {0}", ex.Message));
                AppendLog($"{DateTime.Now:HH:mm:ss.fff} ERROR : {ex.Message}");
                ToggleButton_Log.IsChecked = true;
                // The capture file is gone; a Failed row keeps what was sent.
                if (unattended)
                    ReportStartProblem(unattended, ex.Message, Localize("Str_Error", "Error"), MessageBoxImage.Error, startForm);
            }
            finally
            {
                EndCancellableOperation(cts);
            }
            return null;
        }

        /// <summary>
        /// Build the CF options object for m3u8_cf_bypass.py.
        /// Uses dedicated CF bypass controls (TextBox_CFReferer, TextBox_CFCookie,
        /// Combo_CFImpersonate, CheckBox_CFKeepSegs) for a clean, predictable data path.
        /// </summary>
        /// <summary>
        /// The CF job id (CfCommandBuilder.ComputeJobId) is a hash of this exact string, so
        /// resume only finds last run's segments if every caller sanitizes the title
        /// identically. One method, not three copies of the same three lines.
        /// </summary>
        private string GetCfOutputFileName()
        {
            var titleClean = _utilityService.GetValidFileName(TextBox_Title.Text);
            if (string.IsNullOrWhiteSpace(titleClean)) titleClean = "output";
            if (!titleClean.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) titleClean += ".mp4";
            return titleClean;
        }

        private CfCommandOptions BuildCfOptions(string pythonExe = "python", string? specificSegDir = null)
        {
            string scriptPath = Path.Combine(AppContext.BaseDirectory, "m3u8_cf_bypass.py");
            if (!File.Exists(scriptPath))
                scriptPath = Path.Combine(Environment.CurrentDirectory, "m3u8_cf_bypass.py");

            var titleClean = GetCfOutputFileName();

            var headersDict = HeaderParser.Parse(TextBox_Headers?.Text);

            // Referer: CFReferer non-empty ? CFReferer : headers["Referer"] ?? DeriveReferer(url)
            string referer = "";
            if (!string.IsNullOrWhiteSpace(TextBox_CFReferer?.Text))
            {
                referer = TextBox_CFReferer.Text.Trim();
            }
            else if (headersDict.TryGetValue("Referer", out var refHeader) && !string.IsNullOrWhiteSpace(refHeader))
            {
                referer = refHeader.Trim();
            }
            else
            {
                referer = CfCommandBuilder.DeriveReferer(null, TextBox_URL.Text);
            }

            // Cookie: CFCookie non-empty ? CFCookie : headers["Cookie"] ?? ""
            string cookie = "";
            if (!string.IsNullOrWhiteSpace(TextBox_CFCookie?.Text))
            {
                cookie = TextBox_CFCookie.Text.Trim();
            }
            else if (headersDict.TryGetValue("Cookie", out var cookieHeader) && !string.IsNullOrWhiteSpace(cookieHeader))
            {
                cookie = cookieHeader.Trim();
            }

            // UserAgent: headers["User-Agent"] ?? ""
            string userAgent = "";
            if (headersDict.TryGetValue("User-Agent", out var uaHeader) && !string.IsNullOrWhiteSpace(uaHeader))
            {
                userAgent = uaHeader.Trim();
            }

            // Extra headers: every remaining header passing HeaderPolicy
            var extraHeaders = new List<CapturedHeader>();
            foreach (var kvp in headersDict)
            {
                if (kvp.Key.Equals("Referer", StringComparison.OrdinalIgnoreCase) ||
                    kvp.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ||
                    kvp.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (HeaderPolicy.ShouldForward(kvp.Key))
                {
                    extraHeaders.Add(new CapturedHeader(kvp.Key, kvp.Value));
                }
            }

            string jobId = CfCommandBuilder.ComputeJobId(TextBox_URL.Text, titleClean);
            string segDir = !string.IsNullOrWhiteSpace(specificSegDir)
                ? specificSegDir
                : Path.Combine(AppContext.BaseDirectory, "cf_segments", jobId);

            string? engineTag = (Combo_CFEngine?.SelectedItem is ComboBoxItem cbe) ? cbe.Tag as string : null;
            var urlKind = CurlCommandParser.ClassifyUrl(TextBox_URL.Text ?? string.Empty);
            bool hasKey = !string.IsNullOrWhiteSpace(TextBox_Key?.Text);
            bool isProxy = CfEngineSelector.ShouldUseProxy(engineTag, urlKind, hasKey,
                TextBox_SelectVideo?.Text, TextBox_SelectAudio?.Text, TextBox_SelectSubtitle?.Text,
                TextBox_DropVideo?.Text, TextBox_DropAudio?.Text, TextBox_DropSubtitle?.Text);

            return new CfCommandOptions(
                PythonExe: pythonExe,
                ScriptPath: scriptPath,
                Url: TextBox_URL.Text ?? string.Empty,
                OutputName: titleClean,
                WorkDir: string.IsNullOrWhiteSpace(TextBox_WorkDir.Text)
                    ? Environment.CurrentDirectory
                    : TextBox_WorkDir.Text,
                SegDir: segDir,
                Referer: referer,
                Cookie: cookie,
                Impersonate: (Combo_CFImpersonate?.SelectedItem is ComboBoxItem cfi && cfi.Tag is string tag && !string.IsNullOrEmpty(tag))
                    ? tag
                    : "chrome",
                KeepSegments: CheckBox_CFKeepSegs?.IsChecked == true,
                UserAgent: userAgent,
                ExtraHeaders: extraHeaders,
                Threads: int.TryParse(TextBox_Max?.Text, out var cfThreadCount)
                    ? Math.Clamp(cfThreadCount, 1, 64)
                    : Math.Clamp(Environment.ProcessorCount, 1, 64),
                Serve: isProxy);
        }

        /// <summary>
        /// Clean up stale batch files and pasted lists from %TEMP% directory created in previous runs.
        /// </summary>
        private static void CleanStaleTempBatchFiles()
        {
            try
            {
                var tempDir = Path.GetTempPath();
                var dirInfo = new DirectoryInfo(tempDir);
                var patterns = new[] { "cf_dl_*.bat", "batch_*.bat", "paste_*.txt" };

                foreach (var pattern in patterns)
                {
                    var staleFiles = dirInfo.GetFiles(pattern)
                        .Where(f => (DateTime.Now - f.LastWriteTime).TotalHours > 1);

                    foreach (var file in staleFiles)
                    {
                        try { file.Delete(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Failed to clean stale temp files: {ex.Message}");
            }
        }

        /// <summary>
        /// Launch m3u8_cf_bypass.py via a temp .bat so the console window stays open
        /// and the user can see download progress / errors.
        /// Tracked by IDownloadService so Button_Stop can kill the process tree if cancelled.
        /// </summary>
        private async Task<Core.Jobs.DownloadJob?> StartCloudflareDownloadAsync(bool unattended)
        {
            string scriptPath = Path.Combine(AppContext.BaseDirectory, "m3u8_cf_bypass.py");
            if (!File.Exists(scriptPath))
                scriptPath = Path.Combine(Environment.CurrentDirectory, "m3u8_cf_bypass.py");
            if (!File.Exists(scriptPath))
            {
                ReportStartProblem(unattended,
                    Services.LanguageService.Default.GetString("Str_CfScriptMissing", "m3u8_cf_bypass.py was not found.\nPut it in the same folder as the app."),
                    Services.LanguageService.Default.GetString("Str_CfDialogTitle", "Cloudflare bypass"),
                    MessageBoxImage.Warning);
                return null;
            }

            // Read the whole form before the lookup: the user may open another row while it runs.
            var cfForm = ReadStartForm();
            var titleClean = GetCfOutputFileName();
            string jobId = CfCommandBuilder.ComputeJobId(cfForm.Url, titleClean);
            string jobSegDir = Path.Combine(AppContext.BaseDirectory, "cf_segments", jobId);
            var cfOptions = BuildCfOptions(specificSegDir: jobSegDir);
            var reFallbackOptions = cfForm.Options;
            var pinnedTag = (Combo_CFEngine?.SelectedItem is ComboBoxItem pinned) ? pinned.Tag as string : null;

            var cts = BeginCancellableOperation();
            string? pythonExe = null;
            try
            {
                pythonExe = await _findCurlCffiPython(cts.Token);
            }
            catch (OperationCanceledException)
            {
                SetStatusCancelled();
                return null;
            }
            finally
            {
                EndCancellableOperation(cts);
            }

            if (cts.IsCancellationRequested)
            {
                SetStatusCancelled();
                return null;
            }

            if (string.IsNullOrEmpty(pythonExe))
            {
                ReportStartProblem(unattended,
                    Services.LanguageService.Default.GetString("Str_PyCurlCffiMissing", "No Python interpreter with curl_cffi found.\n\nInstall the dependency once (run in your terminal):\n    pip install curl_cffi\nor: python -m pip install curl_cffi\n\nThen click Start Download again."),
                    Services.LanguageService.Default.GetString("Str_CfDialogTitle", "Cloudflare bypass"),
                    MessageBoxImage.Warning,
                    cfForm);
                return null;
            }

            cfOptions = cfOptions with { PythonExe = pythonExe };
            var saveDir = string.IsNullOrWhiteSpace(cfOptions.WorkDir) ? Environment.CurrentDirectory : cfOptions.WorkDir;

            if (CheckAndShowJobConflict(saveDir, titleClean, null, unattended, cfForm))
            {
                return null;
            }

            // Not written to the form: the row queued below shows it once selected.
            var maskedCommand = CfCommandBuilder.BuildMaskedCommand(cfOptions);

            var downloadService = _downloadServiceFactory();

            Core.Jobs.DownloadJob cfJob = null!;
            cfJob = new Core.Jobs.DownloadJob(
                id: jobId,
                kind: Core.Jobs.JobKind.Cloudflare,
                displayName: string.IsNullOrWhiteSpace(titleClean) ? jobId : titleClean,
                saveDir: saveDir,
                saveName: titleClean,
                run: async (job, cancellationToken) =>
                {
                    using var runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

                    Environment.SetEnvironmentVariable("PYTHONUTF8", "1");
                    Environment.SetEnvironmentVariable("PYTHONIOENCODING", "utf-8");

                    if (cfOptions.Serve)
                    {
                        return await RunCfProxyThenReAsync(job, cfOptions, reFallbackOptions, downloadService, runCts.Token)
                            ? Core.Jobs.JobOutcome.Succeeded
                            : (runCts.IsCancellationRequested ? Core.Jobs.JobOutcome.Cancelled : Core.Jobs.JobOutcome.Failed);
                    }

                    job.SetStatus(Localize("Str_StatusCfRunning", "Running Cloudflare bypass…"));

                    var cfProgress = CreateJobProgressReporter(job);
                    var cfLog = CreateJobLogReporter(job);

                    try
                    {
                        var cfExitCode = await downloadService.StartProcessWithExitCodeAsync(
                            cfOptions.PythonExe, CfCommandBuilder.BuildArguments(cfOptions), cfLog, cfProgress, runCts.Token);

                        if (cfExitCode == 0)
                        {
                            job.ReportProgress(100);
                            job.SetStatus(Localize("Str_StatusSavedTo", "Saved to {0}", saveDir));
                            return Core.Jobs.JobOutcome.Succeeded;
                        }
                        else if (runCts.IsCancellationRequested)
                        {
                            job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                            Dispatcher.InvokeAsync(() =>
                            {
                                if (ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel sel && sel.Id == job.Id)
                                {
                                    SetStatusCancelled();
                                }
                            });
                            return Core.Jobs.JobOutcome.Cancelled;
                        }
                        else if (cfExitCode == 3)
                        {
                            job.SetStatus(Localize("Str_StatusCfPartial", "Partial download saved to {0} (some segments failed).", saveDir));
                            return Core.Jobs.JobOutcome.Failed;
                        }
                        else if (cfExitCode == 4)
                        {
                            job.SetStatus(Localize("Str_StatusCfEncrypted", "Encrypted stream detected (#EXT-X-KEY). Use N_m3u8DL-RE directly with --key."));
                            return Core.Jobs.JobOutcome.Failed;
                        }
                        else if (cfExitCode == 5)
                        {
                            job.SetStatus(Localize("Str_StatusCfAccessDenied", "Access denied (401/403). Check Referer and Cookie credentials."));
                            return Core.Jobs.JobOutcome.Failed;
                        }
                        else if (cfExitCode == 6)
                        {
                            // The manifest has an init segment, a separate rendition or byte ranges,
                            // which only N_m3u8DL-RE can assemble. Auto hands over; a pinned direct
                            // engine is the user's explicit choice, so it is reported instead.
                            if (pinnedTag == "direct")
                            {
                                job.SetStatus(Localize("Str_StatusCfNeedsProxyEngine", "This stream needs the proxy engine. Set the Cloudflare engine to Auto or Proxy."));
                                return Core.Jobs.JobOutcome.Failed;
                            }
                            else
                            {
                                job.AppendLog("The direct downloader cannot assemble this stream. Switching to the proxy engine.");
                                var proxyOptions = cfOptions with { Serve = true };
                                return await RunCfProxyThenReAsync(job, proxyOptions, reFallbackOptions, downloadService, runCts.Token)
                                    ? Core.Jobs.JobOutcome.Succeeded
                                    : (runCts.IsCancellationRequested ? Core.Jobs.JobOutcome.Cancelled : Core.Jobs.JobOutcome.Failed);
                            }
                        }
                        else
                        {
                            job.SetStatus(Localize("Str_StatusCfFailed", "Cloudflare bypass failed — open the Log for details."));
                            return Core.Jobs.JobOutcome.Failed;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (ListView_Jobs.SelectedItem is ViewModels.JobRowViewModel sel && sel.Id == job.Id)
                            {
                                SetStatusCancelled();
                            }
                        });
                        return Core.Jobs.JobOutcome.Cancelled;
                    }
                    catch (Exception ex)
                    {
                        job.SetStatus(ex.Message);
                        job.AppendLog($"Cloudflare error: {ex.Message}");
                        return Core.Jobs.JobOutcome.Failed;
                    }
                });

            cfJob.Options = reFallbackOptions;
            cfJob.Command = maskedCommand;
            return EnqueueDownloadJob(cfJob, unattended, cfForm) ? cfJob : null;
        }

        /// <summary>
        /// Runs the "CF proxy + RE" engine (N1): starts m3u8_cf_bypass.py --serve
        /// directly (no .bat, so its stdout/stdin can be read as a machine
        /// protocol rather than left for a human console), waits for the
        /// PROXY_READY handshake, then points N_m3u8DL-RE at the local proxy
        /// URL and lets it do the actual download — DASH track selection, CENC
        /// decryption and muxing all stay RE's job, Python only contributes the
        /// TLS fingerprint. The proxy is torn down (stdin EOF, then a kill if it
        /// doesn't exit) once RE finishes, whatever the outcome.
        /// </summary>
        /// <returns>Whether the engine finished. Not read from the progress: the engine reports
        /// 100% before it merges, and the merge can still fail.</returns>
        private async System.Threading.Tasks.Task<bool> RunCfProxyThenReAsync(
            Core.Jobs.DownloadJob job,
            CfCommandOptions cfOptions,
            DownloadOptions reOptions,
            Services.IDownloadService downloadService,
            CancellationToken cancellationToken)
        {
            job.SetStatus(Localize("Str_StatusCfProxyStarting", "Starting Cloudflare proxy…"));
            // The engine is pointed at the local proxy below. The row keeps its own options,
            // which say what the user started and what a later Resume reruns.
            reOptions = reOptions.Clone();

            CfProxyHost? proxy = null;
            try
            {
                var started = await CfProxyHost.StartAsync(
                    CfProxyHost.BuildStartInfo(cfOptions.PythonExe, CfCommandBuilder.BuildArguments(cfOptions)),
                    CreateJobLogReporter(job),
                    TimeSpan.FromSeconds(15),
                    cancellationToken);

                switch (started.Status)
                {
                    case CfProxyStartStatus.Ready:
                        proxy = started.Host;
                        break;
                    case CfProxyStartStatus.StartFailed:
                        job.SetStatus(started.Error is null
                            ? Localize("Str_StatusCfProxyStartFailed", "Failed to start Cloudflare proxy.")
                            : Localize("Str_StatusCfProxyStartFailedEx", "Failed to start Cloudflare proxy: {0}", started.Error));
                        return false;
                    case CfProxyStartStatus.Cancelled:
                        job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                        return false;
                    default:
                        job.SetStatus(Localize("Str_StatusCfProxyNotReady", "Cloudflare proxy did not become ready in time — open the Log for details."));
                        return false;
                }

                job.SetStatus(Localize("Str_StatusCfProxyReady", "Cloudflare proxy ready — starting N_m3u8DL-RE…"));

                // The resume record names the source host the user knows, not the local proxy.
                var sourceInput = reOptions.Input;
                reOptions.Input = proxy!.ProxyUrl;
                // The proxy already authenticates the origin leg (Referer/Cookie/UA/
                // impersonation); RE only ever talks to 127.0.0.1 from here on, and a
                // stray Base URL pointing at the real CDN would route straight past
                // the proxy that is doing the TLS-fingerprint bypass.
                reOptions.Headers = string.Empty;
                reOptions.BaseUrl = string.Empty;
                // Neither a custom nor the system proxy may sit between RE and 127.0.0.1:
                // it would be handed loopback traffic it cannot route. The bypass proxy
                // has no upstream-proxy option, so a configured proxy is not applied here.
                if (!string.IsNullOrWhiteSpace(reOptions.Proxy))
                    job.AppendLog("Note: the custom proxy is not used by the Cloudflare proxy engine.");
                reOptions.Proxy = string.Empty;
                reOptions.UseSystemProxy = false;

                Services.ResumeJobStore.Default.Begin(
                    sourceInput,
                    reOptions.SaveName ?? string.Empty,
                    reOptions.SaveDir ?? string.Empty,
                    reOptions.TmpDir ?? string.Empty,
                    jobId: job.Id);

                var reProgress = CreateJobProgressReporter(job);
                var reLog = CreateJobLogReporter(job);

                var succeeded = await downloadService.StartDownloadAsync(reOptions, reProgress, reLog, cancellationToken);

                if (succeeded)
                {
                    Services.ResumeJobStore.Default.Complete(jobId: job.Id);
                    if (_activeResumeJob?.JobId == job.Id)
                    {
                        _activeResumeJob = null;
                        Dispatcher.InvokeAsync(CheckForResumableJob);
                    }
                    job.ReportProgress(100);
                    job.SetStatus(SavedStatus(downloadService, reOptions.SaveDir ?? Environment.CurrentDirectory));
                }
                else if (cancellationToken.IsCancellationRequested)
                {
                    job.SetStatus(Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."));
                }
                else
                {
                    job.SetStatus(Localize("Str_StatusReFailed", "N_m3u8DL-RE failed — open the Log for details."));
                }
                return succeeded;
            }
            finally
            {
                if (proxy != null)
                    await proxy.DisposeAsync();
            }
        }

        private static string SafeGetClipboardText()
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
            }
            catch (ExternalException ex)
            {
                Trace.WriteLine($"Clipboard access failed (external lock): {ex.Message}");
                return string.Empty;
            }
            catch (InvalidOperationException ex)
            {
                Trace.WriteLine($"Clipboard access failed (thread state): {ex.Message}");
                return string.Empty;
            }
        }

        private static void StartExecutableWithArguments(string executablePath, string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = false
            };
            using var process = Process.Start(startInfo);
            if (process == null)
                Trace.WriteLine($"Failed to start process: {executablePath}");
        }

        /// <summary>
        /// Detects the text encoding of a file by reading its byte-order mark.
        /// </summary>
        /// <param name="filePath">Absolute path to the file.</param>
        /// <returns>The detected <see cref="Encoding"/>.</returns>
        public static Encoding DetectFileEncoding(string filePath) =>
            TextEncodingDetector.DetectFromFile(filePath);

        /// <summary>
        /// Detects the text encoding from a file stream by reading its byte-order mark.
        /// </summary>
        /// <param name="stream">An open <see cref="FileStream"/>.</param>
        /// <returns>The detected <see cref="Encoding"/>.</returns>
        public static Encoding DetectFileEncoding(FileStream stream) =>
            TextEncodingDetector.DetectFromStream(stream);

        private void TextBox_Key_PreviewDragEnter(object sender, System.Windows.DragEventArgs e)
        {
            if (HasFileDropData(e))
                MarkDragCopy(e);
        }

        private void TextBox_Key_PreviewDragOver(object sender, System.Windows.DragEventArgs e)
        {
            if (HasFileDropData(e))
                MarkDragCopy(e);
        }

        private void TextBox_Key_PreviewDrop(object sender, System.Windows.DragEventArgs e)
        {
            if (TryGetFirstDroppedPath(e, out var path))
            {
                MarkDragCopy(e);
                if (DropInputRules.IsValidKeyFilePath(path))
                    TextBox_Key.Text = path;
                else
                    MessageBox.Show(
                        Services.LanguageService.Default.GetString("Str_InvalidKeyFileMsg",
                            "That file is not a valid key file. A raw HLS key must be exactly 16 bytes."),
                        Services.LanguageService.Default.GetString("Str_InvalidKeyFileTitle", "Invalid Key File"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void Button_CheckNRe_Click(object sender, RoutedEventArgs e)
        {
            await CheckEngineUpdateAsync(isManual: true);
        }

        private async void Button_EngineDoctor_Click(object sender, RoutedEventArgs e)
        {
            await OpenToolCheckAsync();
        }

        private async Task OpenToolCheckAsync()
        {
            if (Button_EngineDoctor != null) Button_EngineDoctor.IsEnabled = false;
            if (Button_CheckTools != null) Button_CheckTools.IsEnabled = false;
            ShowToolCheckRunning(true);

            try
            {
                var enginePath = string.IsNullOrWhiteSpace(TextBox_EXE?.Text) ? "N_m3u8DL-RE.exe" : TextBox_EXE.Text.Trim();
                if (!Path.IsPathRooted(enginePath))
                {
                    var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    var candidate = Path.Combine(baseDir, enginePath);
                    if (File.Exists(candidate))
                        enginePath = candidate;
                }

                Task<N_m3u8DL_RE_GUI.Core.Entities.EngineDoctorResult> RunDoctor() =>
                    new N_m3u8DL_RE_GUI.Core.Services.EngineDoctorService(enginePath).RunAsync();

                // Read before the check runs: the user may change the box meanwhile.
                var checkedPath = TextBox_EXE?.Text;
                var result = await RunDoctor();
                ShowToolCheckRunning(false);
                _lastDoctorResult = result;
                _lastDoctorEnginePath = checkedPath;
                RefreshSetupCheck();

                var window = new Views.EngineDoctorWindow(
                    result,
                    retryRunner: async () => _lastDoctorResult = await RunDoctor(),
                    onGetEngine: () => Menu_GetDownloader(this, new RoutedEventArgs()))
                {
                    Owner = this,
                    OnNavigateToFfmpegPath = FocusFfmpegPath
                };

                window.ShowDialog();
                RefreshSetupCheck();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Localize("Str_Error", "Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                ShowToolCheckRunning(false);
                if (Button_EngineDoctor != null) Button_EngineDoctor.IsEnabled = true;
                RefreshEngineState();
            }
        }

        /// <summary>
        /// Tool Check can take up to 40 s; while it runs its buttons say "Checking..." rather than
        /// only greying out.
        /// </summary>
        internal void ShowToolCheckRunning(bool running)
        {
            SetButtonText(Button_CheckTools, running ? "Str_UpdateChecking" : "Str_CheckToolsLink");
            SetButtonText(Button_EngineDoctor, running ? "Str_UpdateChecking" : "Str_CheckDoctorNow");
        }

        // Text and accessible name from one string resource, so both follow the language.
        private static void SetButtonText(Button button, string key)
        {
            button.SetResourceReference(ContentControl.ContentProperty, key);
            button.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, key);
        }

        private void FocusFfmpegPath()
        {
            Activate();
            NavigateTo(ShellPage.Settings);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                TextBox_FFmpegPath?.Focus();
                TextBox_FFmpegPath?.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private async System.Threading.Tasks.Task CheckEngineUpdateAsync(bool isManual)
        {
            if (_isCheckingEngineUpdate) return;
            _isCheckingEngineUpdate = true;

            try
            {
                if (Button_CheckNRe != null) Button_CheckNRe.IsEnabled = false;
                if (TextBlock_NReStatus != null) SetLocalizedText(TextBlock_NReStatus, "Str_UpdateChecking", "Checking...");

                var enginePath = string.IsNullOrWhiteSpace(TextBox_EXE?.Text) ? "N_m3u8DL-RE.exe" : TextBox_EXE.Text.Trim();
                var updateCheck = new N_m3u8DL_RE_GUI.Core.Services.GitHubUpdateCheckService();
                var service = new N_m3u8DL_RE_GUI.Core.Services.EngineUpdateCheckService(updateCheck, enginePath);

                var result = await service.CheckAsync();

                if (result.Local == null)
                {
                    if (TextBlock_NReStatus != null)
                    {
                        TextBlock_NReStatus.ToolTip = null;
                        // A present exe that times out, crashes or prints no version is a failed check, not a missing file.
                        if (File.Exists(enginePath))
                            SetLocalizedText(TextBlock_NReStatus, "Str_UpdateCheckFailed", "Could not check for updates — check your connection.");
                        else
                            SetLocalizedText(TextBlock_NReStatus, "Str_UpdateEngineNotFound", "N_m3u8DL-RE.exe not found");
                    }
                    return;
                }

                var localVersionText = $"v{result.Local}";
                if (TextBlock_SettingsEngineVersion != null)
                    TextBlock_SettingsEngineVersion.Text = $"N_m3u8DL-RE {localVersionText}";
                if (TextBlock_NReStatus != null)
                    TextBlock_NReStatus.ToolTip = $"N_m3u8DL-RE {localVersionText}";

                void SetFailedStatus()
                {
                    if (TextBlock_NReStatus != null)
                    {
                        // The heading already shows the version; a silent automatic check says nothing.
                        if (isManual)
                            SetLocalizedText(TextBlock_NReStatus, "Str_UpdateCheckFailed", "Could not check for updates — check your connection.");
                        else
                            TextBlock_NReStatus.Text = string.Empty;
                    }
                }

                switch (result.Remote?.Status)
                {
                    case N_m3u8DL_RE_GUI.Core.Services.UpdateCheckStatus.UpdateAvailable:
                        if (TextBlock_NReStatus != null)
                        {
                            SetLocalizedText(TextBlock_NReStatus, "Str_UpdateAvailable", "{0} available!", result.Remote.LatestVersion);
                        }
                        if (isManual)
                        {
                            var url = result.Remote.ReleaseUrl;
                            if (string.IsNullOrEmpty(url))
                                url = "https://github.com/nilaoda/N_m3u8DL-RE/releases/latest";
                            StartShellTarget(url);
                        }
                        break;

                    case N_m3u8DL_RE_GUI.Core.Services.UpdateCheckStatus.UpToDate:
                        if (TextBlock_NReStatus != null)
                        {
                            // The heading shows the version, so the status line only says it is current.
                            SetLocalizedText(TextBlock_NReStatus, "Str_UpdateLatest", "✓ Latest version");
                        }
                        break;

                    case N_m3u8DL_RE_GUI.Core.Services.UpdateCheckStatus.CheckFailed:
                    default:
                        SetFailedStatus();
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[EngineUpdateCheck] Exception during check: {ex.Message}");
                if (TextBlock_NReStatus != null)
                {
                    if (isManual)
                        SetLocalizedText(TextBlock_NReStatus, "Str_UpdateCheckFailed", "Could not check for updates — check your connection.");
                    else
                        TextBlock_NReStatus.Text = "";
                }
            }
            finally
            {
                _isCheckingEngineUpdate = false;
                if (Button_CheckNRe != null)
                {
                    Button_CheckNRe.IsEnabled = ViewModels.SettingsPathValidation.ValidateEnginePath(TextBox_EXE?.Text) == null;
                }
            }
        }
    }
}


