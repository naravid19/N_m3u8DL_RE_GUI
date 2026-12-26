#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using N_m3u8DL_RE_GUI.Core.NativeBridge;
using N_m3u8DL_RE_GUI.Core.Services;
using N_m3u8DL_RE_GUI.Services;
using N_m3u8DL_RE_GUI.ViewModels;

namespace N_m3u8DL_RE_GUI;

/// <summary>Application entry point and global failure handling.</summary>
public partial class App : System.Windows.Application
{
    /// <summary>Kept alive for the process lifetime; see the comment where it is created in OnStartup.</summary>
    private static Mutex? _singleInstanceMutex;

    /// <summary>
    /// Held by whoever uses the work folder of the update: the window that downloads one or has it
    /// ready, then the installer (see <see cref="InstallUpdate"/>).
    /// </summary>
    private const string InstallingMutexName = NativeHostManifest.SingleInstanceMutexName + ".Updating";

    internal static bool IsOnlyInstance { get; private set; }

    internal static bool IsUpdateInstalling()
    {
        if (!Mutex.TryOpenExisting(InstallingMutexName, out var installer)) return false;
        installer.Dispose();
        return true;
    }

    /// <summary>Takes the update for this window, until disposed or the app ends. Null when another window or an installer has it.</summary>
    internal static IDisposable? ClaimUpdate()
    {
        var claim = new Mutex(initiallyOwned: false, InstallingMutexName, out var isMine);
        if (isMine) return claim;
        claim.Dispose();
        return null;
    }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint SetErrorMode(uint mode);

        /// <summary>
        /// A program the app starts fails with an exit code, not with a Windows dialog that waits for a
        /// click, for example when its DLL is missing. Every child process inherits this.
        /// </summary>
        internal static void HideSystemErrorDialogs()
        {
            const uint failCriticalErrors = 1; // SEM_FAILCRITICALERRORS
            SetErrorMode(SetErrorMode(0) | failCriticalErrors);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            HideSystemErrorDialogs();

            // Chrome launches a native messaging host with the calling
            // extension's origin as the first argument. In that mode there is
            // no user and no window: take the message, queue it, and exit immediately.
            if (NativeHostManifest.IsNativeHostLaunch(e.Args))
            {
                RunNativeHost();
                Shutdown();
                return;
            }

            if (e.Args is [AppUpdater.ApplyArgument, var appDir, ..])
            {
                InstallUpdate(appDir, restart: e.Args.Contains(AppUpdater.RestartArgument));
                Shutdown();
                return;
            }

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            // Held for the process lifetime, never waited on or released: its
            // mere existence is what EnsureGuiRunning checks for. Created
            // before anything else in this branch so a host process racing a
            // GUI that is still starting up sees it as early as possible.
            // Guarded like NativeHostRegistrar.Register(): this is a
            // convenience for the browser handoff, and failing it must never
            // stop the app itself from opening.
            try
            {
                _singleInstanceMutex = new Mutex(initiallyOwned: false, NativeHostManifest.SingleInstanceMutexName, out var isNew);
                IsOnlyInstance = isNew;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Single-instance mutex unavailable: {ex.Message}");
            }

            ViewModelLocator.Initialize();
            NativeHostRegistrar.Register();

            try
            {
                var configService = new JsonConfigService();
                var config = configService.Load("config.txt");
                var initialLang = MainWindowConfigMapper.ResolveGuiLanguage(config);
                LanguageService.Default.SetLanguage(initialLang);
                var initialTheme = MainWindowConfigMapper.ResolveTheme(config);
                ThemeManager.Apply(initialTheme);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Failed to initialize startup language or theme: {ex.Message}");
            }

            base.OnStartup(e);
        }

        /// <summary>
        /// Reads the one message Chrome sends, queues its payload, and makes
        /// sure a GUI exists to drain it. Answers on stdout so the extension
        /// can tell the difference between "handed off" and "no GUI installed".
        /// </summary>
        private static void RunNativeHost()
        {
            using var stdout = Console.OpenStandardOutput();
            try
            {
                using var stdin = Console.OpenStandardInput();

                var request = NativeMessageCodec.ReadMessage(stdin);
                if (request is null)
                    return;

                string? payload = null;
                string? type = null;
                using (var doc = JsonDocument.Parse(request))
                {
                    if (doc.RootElement.TryGetProperty("payload", out var value))
                        payload = value.GetString();
                    if (doc.RootElement.TryGetProperty("type", out var kind))
                        type = kind.GetString();
                }

                // A availability probe from the popup. Answer without queueing
                // anything and without starting the GUI.
                if (type == "ping")
                {
                    var manifest = Path.Combine(AppContext.BaseDirectory, "extension-chrome", "manifest.json");
                    NativeMessageCodec.WriteMessage(stdout, NativeHostManifest.BuildPingReply(
                        typeof(App).Assembly.GetName().Version,
                        File.Exists(manifest) ? File.ReadAllText(manifest) : null,
                        IsGuiRunning()));
                    return;
                }

                if (string.IsNullOrWhiteSpace(payload))
                {
                    NativeMessageCodec.WriteMessage(stdout, "{\"ok\":false,\"error\":\"empty payload\"}");
                    return;
                }

                new CaptureInbox().Write(payload);
                EnsureGuiRunning();

                NativeMessageCodec.WriteMessage(stdout, "{\"ok\":true}");
            }
            catch (Exception ex)
            {
                try
                {
                    var message = JsonSerializer.Serialize(new { ok = false, error = ex.Message });
                    NativeMessageCodec.WriteMessage(stdout, message);
                }
                catch (Exception inner)
                {
                    Trace.WriteLine($"Native host could not report a failure: {inner.Message}");
                }
            }
        }

        /// <summary>
        /// Runs in the new version, started from the work folder by the old one as it closes:
        /// installs itself over the old one. See <see cref="AppUpdater"/>.
        /// </summary>
        private static void InstallUpdate(string appDir, bool restart)
        {
            using var installing = new Mutex(initiallyOwned: false, InstallingMutexName);
            try
            {
                AppUpdater.Apply(AppContext.BaseDirectory, appDir, patience: TimeSpan.FromSeconds(30));
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[Update] {ex}");
                var config = new JsonConfigService().Load(Path.Combine(appDir, "config.txt"));
                LanguageService.Default.SetLanguage(MainWindowConfigMapper.ResolveGuiLanguage(config));
                ReportUpdateNotInstalled(ex);
            }

            if (restart)
            {
                using var app = Process.Start(new ProcessStartInfo(Path.Combine(appDir, AppUpdater.ExeName))
                {
                    UseShellExecute = true,
                    WorkingDirectory = appDir
                });
            }
        }

        /// <summary>No window is left at this point, so a dialog is the only place to say it.</summary>
        internal static void ReportUpdateNotInstalled(Exception reason) =>
            System.Windows.MessageBox.Show(
                LanguageService.Default.GetString("Str_UpdateApplyFailedMsg",
                    "The update could not be installed, so your version stays as it was. Close every window of the app and try again.")
                    + "\n\n" + reason.Message,
                LanguageService.Default.GetString("Str_UpdateApplyFailedTitle", "Update Not Installed"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

        /// <summary>
        /// Starts the GUI unless one is already up.
        ///
        /// Checks for the named mutex a real GUI holds for its whole
        /// lifetime, not for another process sharing this executable's
        /// image name — a process-name check cannot tell a running GUI
        /// apart from another native-host process that is transiently
        /// alive under the same name, so two Download clicks close enough
        /// together could each see the other's host process, each
        /// conclude a GUI already exists, and neither would start one.
        /// </summary>
        private static void EnsureGuiRunning()
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
                return;

            if (IsGuiRunning())
                return;

            // Firefox kills the host's whole Job object when the host exits, GUI included, unless
            // the GUI breaks away from it. Fall back to a plain start where breakaway is refused.
            if (BreakawayLauncher.TryStart(exePath) is not null)
                return;

            using var process = Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
        }

        private static bool IsGuiRunning()
        {
            if (!Mutex.TryOpenExisting(NativeHostManifest.SingleInstanceMutexName, out var gui)) return false;
            gui.Dispose();
            return true;
        }

        /// <summary>
        /// Catches anything escaping an async void event handler. Without this the
        /// process terminates silently and the user loses their unsaved settings.
        /// </summary>
        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Trace.WriteLine($"Unhandled UI exception: {e.Exception}");

            System.Windows.MessageBox.Show(
                string.Format(
                    LanguageService.Default.GetString("Str_UnexpectedErrorMsg",
                        "{0}\n\nThe app is still running, but the last action did not finish."),
                    e.Exception.Message),
                LanguageService.Default.GetString("Str_UnexpectedErrorTitle", "Something went wrong"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            e.Handled = true;
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            // Cannot be handled — the runtime is already tearing down. Log for a crash dump.
            Trace.WriteLine($"Fatal unhandled exception: {e.ExceptionObject}");
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            Trace.WriteLine($"Unobserved task exception: {e.Exception}");
            e.SetObserved();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ViewModelLocator.Cleanup();
            base.OnExit(e);
        }
    }
