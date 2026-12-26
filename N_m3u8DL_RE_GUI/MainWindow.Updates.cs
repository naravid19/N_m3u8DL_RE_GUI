#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.ViewModels;

namespace N_m3u8DL_RE_GUI
{
    /// <summary>How far the update of the app itself has come.</summary>
    internal enum UpdateStep { None, Available, Downloading, Ready }

    // The app's own update: the sidebar notice and the first row of Settings, Updates.
    // One button there does the next step: check, download, cancel, restart.
    public partial class MainWindow
    {
        private const string LatestReleaseUrl = "https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/latest";

        private UpdateStep _updateStep;
        private string _updateVersion = "";
        private string _updateUrl = LatestReleaseUrl;
        private string? _updateFolder;   // the unpacked new version, once Ready
        private CancellationTokenSource? _updateCts;
        private IDisposable? _updateClaim;   // kept while Ready: the folder must stay until this window closes
        private bool _isCheckingUpdate;
        private bool _restartAfterUpdate;

        // A development build is a folder of DLLs; a release is one exe that can replace itself.
        private bool _canUpdateInPlace = !File.Exists(Path.Combine(AppContext.BaseDirectory, "N_m3u8DL_RE_GUI.dll"));

        internal void ShowUpdate(UpdateStep step, string version)
        {
            _updateStep = step;
            _updateVersion = version;

            var shown = step == UpdateStep.None ? Visibility.Collapsed : Visibility.Visible;
            Button_UpdateBadge.Visibility = shown;
            TextBlock_UpdateNotes.Visibility = shown;
            ShowUpdateBadge();

            var (label, name) = step switch
            {
                UpdateStep.None => ("Str_CheckUpdateNow", "Str_A11yCheckGuiNow"),
                UpdateStep.Downloading => ("Str_CancelNewDownload", "Str_CancelNewDownload"),
                UpdateStep.Ready => ("Str_UpdateRestart", "Str_UpdateRestart"),
                _ => _canUpdateInPlace ? ("Str_UpdateDownload", "Str_UpdateDownload") : ("Str_UpdateOpenPage", "Str_UpdateOpenPage")
            };
            Button_CheckUpdate.SetResourceReference(ContentControl.ContentProperty, label);
            Button_CheckUpdate.SetResourceReference(AutomationProperties.NameProperty, name);
            Button_CheckUpdate.Style = (Style)FindResource(
                step is UpdateStep.Available or UpdateStep.Ready ? "ButtonStyle" : "SecondaryButtonStyle");

            switch (step)
            {
                case UpdateStep.Available:
                    SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateAvailable", "{0} available!", version);
                    break;
                case UpdateStep.Downloading:
                    ShowUpdateProgress(0);
                    break;
                case UpdateStep.Ready:
                    SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateReady", "{0} is ready. It installs when the app closes.", version);
                    break;
            }
        }

        private void ShowUpdateProgress(int percent) =>
            SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateDownloading", "Downloading {0}: {1}%", _updateVersion, percent);

        /// <summary>
        /// The notice reads "v2.2.0 available!"; on the rail only its icon shows, so the
        /// tooltip carries the text too.
        /// </summary>
        private void ShowUpdateBadge()
        {
            var text = Localize("Str_UpdateAvailable", "{0} available!", _updateVersion);
            TextBlock_UpdateBadge.Text = text;
            Button_UpdateBadge.ToolTip = text + "\n" + Localize("Str_UpdateBadgeTooltip", "Open Settings to install it");
        }

        private void Button_UpdateBadge_Click(object sender, RoutedEventArgs e)
        {
            NavigateTo(ShellPage.Settings);
            // Once the page is laid out; focusing also scrolls the row into view.
            Dispatcher.BeginInvoke(() => Button_CheckUpdate.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void Hyperlink_UpdateNotes_Click(object sender, RoutedEventArgs e) => StartShellTarget(_updateUrl);

        private async void Button_CheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            switch (_updateStep)
            {
                case UpdateStep.None:
                    await CheckGuiUpdateAsync(isManual: true);
                    break;
                case UpdateStep.Available when _canUpdateInPlace:
                    await DownloadGuiUpdateAsync();
                    break;
                case UpdateStep.Available:
                    StartShellTarget(_updateUrl);
                    break;
                case UpdateStep.Downloading:
                    _updateCts?.Cancel();
                    break;
                case UpdateStep.Ready:
                    // The normal way out: it asks about running downloads and saves the settings.
                    _restartAfterUpdate = true;
                    Close();
                    _restartAfterUpdate = false;   // still here: the user chose to stay
                    break;
            }
        }

        private async Task CheckGuiUpdateAsync(bool isManual)
        {
            if (_isCheckingUpdate) return;
            _isCheckingUpdate = true;
            Button_CheckUpdate.IsEnabled = false;
            SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateChecking", "Checking...");

            try
            {
                var currentVer = typeof(App).Assembly.GetName().Version;
                if (currentVer == null)
                {
                    // No safe guess exists: too low nags about the installed version, too
                    // high hides every real update. Say nothing rather than mislead.
                    SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateNoVersion", "Could not determine this app's version.");
                    return;
                }

                var result = await new GitHubUpdateCheckService().CheckForUpdateAsync("naravid19", "N_m3u8DL_RE_GUI", currentVer);
                switch (result.Status)
                {
                    case UpdateCheckStatus.UpdateAvailable:
                        _updateUrl = result.ReleaseUrl;
                        ShowUpdate(UpdateStep.Available, result.LatestVersion);
                        break;

                    case UpdateCheckStatus.UpToDate:
                        SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateLatest", "✓ Latest version");
                        break;

                    default:
                        // A silent automatic check says nothing.
                        if (isManual)
                            SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateCheckFailed", "Could not check for updates — check your connection.");
                        else
                            TextBlock_UpdateStatus.Text = "";
                        break;
                }
            }
            finally
            {
                _isCheckingUpdate = false;
                Button_CheckUpdate.IsEnabled = true;
            }
        }

        internal async Task DownloadGuiUpdateAsync()
        {
            _updateClaim = App.ClaimUpdate();
            if (_updateClaim is null)
            {
                SetLocalizedText(TextBlock_UpdateStatus, "Str_UpdateElsewhere", "The other app window already has this update. Close this window, then install it there.");
                return;
            }

            using var cts = _updateCts = new CancellationTokenSource();
            ShowUpdate(UpdateStep.Downloading, _updateVersion);
            var shown = 0;
            var progress = new Progress<double>(share =>
            {
                var percent = (int)(share * 100);
                if (percent == shown || _updateStep != UpdateStep.Downloading) return;
                ShowUpdateProgress(shown = percent);
            });

            try
            {
                _updateFolder = await new AppUpdater().DownloadAsync(_updateVersion, AppContext.BaseDirectory, progress, cts.Token);
                cts.Token.ThrowIfCancellationRequested();   // pressed after the download returned, before this line ran
                ShowUpdate(UpdateStep.Ready, _updateVersion);
            }
            catch (OperationCanceledException)
            {
                ShowUpdate(UpdateStep.Available, _updateVersion);
            }
            catch (UpdateException ex)
            {
                Trace.WriteLine($"[Update] {ex}");
                ShowUpdateFailure(ex.Reason);
            }
            finally
            {
                _updateCts = null;
                if (_updateStep != UpdateStep.Ready)
                {
                    _updateClaim.Dispose();
                    _updateClaim = null;
                }
            }
        }

        internal void ShowUpdateFailure(UpdateFailure reason)
        {
            // Trying again cannot help when the folder is read-only; the release page can.
            if (reason == UpdateFailure.Folder)
                _canUpdateInPlace = false;
            ShowUpdate(UpdateStep.Available, _updateVersion);

            var (key, fallback) = reason switch
            {
                UpdateFailure.Download => ("Str_UpdateFailedDownload", "The download did not finish. Check your connection and try again."),
                UpdateFailure.Damaged => ("Str_UpdateFailedDamaged", "The download does not match the release, so it was not installed. Try again later."),
                _ => ("Str_UpdateFailedFolder", "The app folder cannot be written, or the disk is full. Get the new version from its download page.")
            };
            SetLocalizedText(TextBlock_UpdateStatus, key, fallback);
        }

        /// <summary>
        /// Last thing the closing window does. The new exe waits for this one to end, then
        /// replaces it. Not when Windows is shutting down: it would be killed halfway.
        /// </summary>
        private void InstallUpdateOnExit()
        {
            if (_updateStep != UpdateStep.Ready || _sessionEnding)
                return;

            try
            {
                var installer = new ProcessStartInfo(Path.Combine(_updateFolder!, AppUpdater.ExeName))
                {
                    UseShellExecute = false,
                    WorkingDirectory = AppContext.BaseDirectory
                };
                installer.ArgumentList.Add(AppUpdater.ApplyArgument);
                installer.ArgumentList.Add(AppContext.BaseDirectory);
                if (_restartAfterUpdate)
                    installer.ArgumentList.Add(AppUpdater.RestartArgument);
                using var process = Process.Start(installer);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[Update] {ex}");
                App.ReportUpdateNotInstalled(ex);
            }
        }

        /// <summary>
        /// Removes the files of a finished or dropped update, once its installer has had time to
        /// end. Another window may be downloading one, and an installer may still be waiting.
        /// </summary>
        private async Task CleanUpAfterUpdateAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (App.IsOnlyInstance && !App.IsUpdateInstalling() && _updateStep is UpdateStep.None or UpdateStep.Available)
                await Task.Run(() => AppUpdater.CleanUp(AppContext.BaseDirectory));
        }
    }
}
