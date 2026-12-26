#nullable enable
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Jobs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Implementation of download service using N_m3u8DL-RE executable or arbitrary processes.
/// Owns process lifecycle and process-tree cancellation safety.
/// </summary>
public class DownloadService : IDownloadService
{
    private Process? _currentProcess;
    private CancellationTokenSource? _cancellationTokenSource;
    private readonly object _lockObject = new();

    private static bool SafeIsRunning(Process? process)
    {
        if (process == null) return false;
        try
        {
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    public bool IsDownloading
    {
        get
        {
            lock (_lockObject)
            {
                return SafeIsRunning(_currentProcess);
            }
        }
    }

    public string? PartsDir { get; private set; }

    public bool MuxFailed { get; private set; }

    public async Task<bool> StartDownloadAsync(
        DownloadOptions options,
        IProgress<DownloadProgress>? progressCallback = null,
        Action<string>? logCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (IsDownloading)
        {
            logCallback?.Invoke("Download is already in progress. Please wait for it to complete.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.Input))
        {
            logCallback?.Invoke("Please enter a URL to download.");
            return false;
        }

        var exePath = string.IsNullOrWhiteSpace(options.ExePath) ? "N_m3u8DL-RE.exe" : options.ExePath;
        if (!System.IO.File.Exists(exePath))
        {
            logCallback?.Invoke($"File not found: {exePath}");
            logCallback?.Invoke("Please download N_m3u8DL-RE.exe from: https://github.com/nilaoda/N_m3u8DL-RE/releases");
            return false;
        }

        PartsDir = null;
        MuxFailed = false;
        var userRequestedDelAfterDone = options.DelAfterDone;

        var maxEngineAttempts = 1 + Math.Max(0, options.AutoRetryCount);
        if ((maxEngineAttempts > 1 || options.AllowMissingSegments) && options.DelAfterDone)
        {
            // Recovery needs the engine cache after a failed run. N_m3u8DL-RE may
            // otherwise remove the task directory before the tolerant merge can audit it.
            options.DelAfterDone = false;
            logCallback?.Invoke("Temporary segment cleanup disabled for failure recovery.");
        }
        if ((maxEngineAttempts > 1 || options.AllowMissingSegments) && string.IsNullOrWhiteSpace(options.SaveName))
        {
            // N_m3u8DL-RE otherwise generates a timestamped name on every launch.
            // Pin it once so retries target the same temp directory and can reuse
            // already downloaded segments instead of starting from zero.
            options.SaveName = CreateRetrySaveName(options.Input!, DateTime.Now);
            logCallback?.Invoke($"Retry cache pinned to save name: {options.SaveName}");
        }

        // The result is read from the engine's own records: WARN says the mux began, INFO says "Done".
        // So the engine always writes those, and the level the user picked only thins out the log.
        var shownLevel = options.LogLevel;
        var needsRecords = shownLevel is "WARN" or "ERROR" or "OFF";
        Action<string>? engineLog = needsRecords && logCallback != null
            ? line => { if (!LogLevelClassifier.IsHiddenAt(shownLevel, line)) logCallback(line); }
            : logCallback;

        // One sum for every attempt: a retry finds the parts of the last one on the disk.
        var tracks = new TrackProgressSum();
        EngineRunResult result = new(false, ConsoleOutputParser.EngineOutcome.None);
        for (var attempt = 1; attempt <= maxEngineAttempts; attempt++)
        {
            if (attempt > 1)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(30, 5 * (attempt - 1)));
                logCallback?.Invoke($"Retry {attempt - 1}/{maxEngineAttempts - 1} in {delay.TotalSeconds:0}s — existing segments are reused.");
                try { await Task.Delay(delay, cancellationToken); }
                catch (OperationCanceledException) { return false; }
            }

            logCallback?.Invoke(attempt == 1
                ? "Starting download..."
                : $"Download attempt {attempt} of {maxEngineAttempts}...");
            var engineOptions = options.Clone();
            if (needsRecords)
                engineOptions.LogLevel = "INFO";
            var args = ArgsBuilder.Build(engineOptions);
            logCallback?.Invoke($"Command: {exePath} {args}");

            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = TextEncodingDetector.AnsiFallback,
                StandardErrorEncoding = TextEncodingDetector.AnsiFallback
            };

            result = await StartTrackedProcessWithOutcomeAsync(
                startInfo, engineLog, progressCallback, cancellationToken,
                stopOnHttpBlocked: options.AutoCfFallback, tracks);

            // Every track is saved by then, so running again would only download them twice.
            if (result.MuxFailed && !cancellationToken.IsCancellationRequested)
            {
                MuxFailed = true;
                logCallback?.Invoke($"The tracks could not be muxed into one file. They are saved as separate files in: {options.SaveDir}");
                progressCallback?.Report(100);
            }

            if (result.Success || MuxFailed)
            {
                // Without a merge the parts are the whole download, so the cleanup must not run. The
                // engine merges a live recording only while it records; pipe mux turns that on too.
                if (options.SkipMerge || (result.Live && !options.LiveRealTimeMerge && !options.LivePipeMux))
                {
                    PartsDir = SegmentAuditService.ResolveTaskDirForCleanup(options.TmpDir, options.SaveName)
                        ?? (string.IsNullOrWhiteSpace(options.TmpDir) ? Environment.CurrentDirectory : options.TmpDir);
                    logCallback?.Invoke($"The parts were not merged into one file. They are in: {PartsDir}");
                    if (!options.SkipMerge)
                        logCallback?.Invoke("To get one file from a live recording, turn on 'Merge while recording' in the Live options.");
                    return true;
                }

                if (userRequestedDelAfterDone)
                    TryCleanupTempDirectory(options, logCallback);
                return true;
            }

            if (cancellationToken.IsCancellationRequested)
                break;

            // A browser-TLS fallback is already available, so do not spend the
            // remaining engine attempts repeating a request that the CDN blocked.
            if (options.AutoCfFallback && result.Outcome == ConsoleOutputParser.EngineOutcome.HttpBlocked)
                break;

            if (result.Outcome != ConsoleOutputParser.EngineOutcome.FatalError
                && result.Outcome != ConsoleOutputParser.EngineOutcome.HttpBlocked
                && !result.Incomplete)
                break; // cancelled or crashed — retrying will not help
        }

        if (cancellationToken.IsCancellationRequested)
            return false;

        // CF-bypass fallback: 404/403 from a CF-protected CDN usually means the
        // engine's TLS fingerprint was blocked, not that segments are gone.
        if (options.AutoCfFallback && result.Outcome == ConsoleOutputParser.EngineOutcome.HttpBlocked)
        {
            logCallback?.Invoke("Engine failed with HTTP-blocking symptoms — trying the Cloudflare bypass path (browser TLS fingerprint) once.");
            var cfOk = await TryCfFallbackAsync(options, logCallback, progressCallback, cancellationToken);
            if (cfOk)
            {
                if (userRequestedDelAfterDone)
                    TryCleanupTempDirectory(options, logCallback);
                return true;
            }
        }

        // Last resort: merge what we have when the user tolerates missing segments.
        if (options.AllowMissingSegments)
        {
            var merged = await TryMergePartialSegmentsAsync(options, logCallback, cancellationToken);
            if (merged != null)
            {
                if (userRequestedDelAfterDone)
                    TryCleanupTempDirectory(options, logCallback);
                progressCallback?.Report(100);
                return true;
            }
        }

        return false;
    }

    public async Task<bool> StartProcessAsync(
        string fileName,
        string arguments,
        Action<string>? logCallback = null,
        IProgress<DownloadProgress>? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        var exitCode = await StartProcessWithExitCodeAsync(fileName, arguments, logCallback, progressCallback, cancellationToken);
        return exitCode == 0;
    }

    public Task<int> StartProcessWithExitCodeAsync(
        string fileName,
        string arguments,
        Action<string>? logCallback = null,
        IProgress<DownloadProgress>? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (IsDownloading)
        {
            logCallback?.Invoke("A process is already in progress. Please wait for it to complete.");
            return Task.FromResult(-1);
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            logCallback?.Invoke("Process target file path is required.");
            return Task.FromResult(-1);
        }

        // This runs a batch script, which starts with "chcp 65001", or the Cloudflare script in
        // Python's UTF-8 mode. Only the engine, started without them, writes in the system code page.
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        return StartTrackedProcessWithExitCodeAsync(startInfo, logCallback, progressCallback, cancellationToken);
    }

    internal readonly record struct EngineRunResult(
        bool Success,
        ConsoleOutputParser.EngineOutcome Outcome,
        bool Incomplete = false,
        int ExitCode = 0,
        bool Live = false,
        bool MuxFailed = false);

    private async Task<int> StartTrackedProcessWithExitCodeAsync(
        ProcessStartInfo startInfo,
        Action<string>? logCallback,
        IProgress<DownloadProgress>? progressCallback,
        CancellationToken cancellationToken)
    {
        var result = await StartTrackedProcessWithOutcomeAsync(
            startInfo, logCallback, progressCallback, cancellationToken);
        return result.ExitCode;
    }

    internal Func<ProcessStartInfo, Action<string>?, IProgress<DownloadProgress>?, CancellationToken, bool, Task<EngineRunResult>>? EngineProcessRunner { get; set; }
    internal Func<ProcessStartInfo, Task<bool>>? FallbackProcessRunner { get; set; }

    internal async Task<EngineRunResult> StartTrackedProcessWithOutcomeAsync(
        ProcessStartInfo startInfo,
        Action<string>? logCallback,
        IProgress<DownloadProgress>? progressCallback,
        CancellationToken cancellationToken,
        bool stopOnHttpBlocked = false,
        TrackProgressSum? tracks = null)
    {
        if (EngineProcessRunner != null)
            return await EngineProcessRunner(startInfo, logCallback, progressCallback, cancellationToken, stopOnHttpBlocked);

        Process? process = null;
        CancellationTokenSource? cts = null;
        var httpBlockedStopRequested = 0;

        lock (_lockObject)
        {
            if (SafeIsRunning(_currentProcess))
            {
                logCallback?.Invoke("A process is already in progress. Please wait for it to complete.");
                return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.None, ExitCode: -1);
            }

            cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _cancellationTokenSource = cts;

            process = new Process { StartInfo = startInfo };
            _currentProcess = process;
        }

        try
        {
            if (!process.Start())
            {
                logCallback?.Invoke($"Failed to start process: {startInfo.FileName}");
                return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.None, ExitCode: -1);
            }

            // N_m3u8DL-RE's redirected progress frames contain no newline at all, so
            // BeginOutputReadLine never fires until the process exits. Pump the raw
            // byte streams manually and classify each chunk via the parser.
            var forwarder = new OutputForwarder(logCallback, progressCallback, tracks ?? new TrackProgressSum(), () =>
            {
                if (stopOnHttpBlocked && Interlocked.Exchange(ref httpBlockedStopRequested, 1) == 0)
                    cts!.Cancel();
            });
            var encoding = startInfo.StandardOutputEncoding ?? TextEncodingDetector.AnsiFallback;
            var errEncoding = startInfo.StandardErrorEncoding ?? TextEncodingDetector.AnsiFallback;

            var stdoutTask = PumpStreamAsync(process.StandardOutput.BaseStream, forwarder, encoding, cts.Token);
            var stderrTask = PumpStreamAsync(process.StandardError.BaseStream, forwarder, errEncoding, cts.Token);

            try
            {
                await process.WaitForExitAsync(cts.Token);

                // Data already in the pipe drains in milliseconds. A grandchild (ffmpeg,
                // mp4decrypt) that inherited the handle can keep it open past the engine's
                // exit, so EOF may never come: stop waiting and release the pumps.
                try
                {
                    await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(5), cts.Token);
                }
                catch (TimeoutException)
                {
                    logCallback?.Invoke("Engine exited but its output pipe stayed open; continuing without waiting for EOF.");
                    cts.Cancel();
                }
            }
            catch (OperationCanceledException)
            {
                forwarder.FlushPending(); // don't lose the engine's last lines (e.g. the 403/404 record)
                if (Volatile.Read(ref httpBlockedStopRequested) != 0)
                {
                    logCallback?.Invoke("HTTP 403/404 detected — stopping engine retries to start Cloudflare fallback.");
                    return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.HttpBlocked, ExitCode: 1);
                }

                logCallback?.Invoke("Process execution was cancelled.");
                return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.None, ExitCode: -1);
            }

            forwarder.FlushPending();

            // N_m3u8DL-RE exits 0 even when the download failed, so the exit code alone
            // is not sufficient: a failure signature or an incomplete video bar means failure.
            var outcome = forwarder.Outcome;
            var incomplete = forwarder.VideoSegmentsIncomplete;
            var success = process.ExitCode == 0
                && outcome == ConsoleOutputParser.EngineOutcome.None
                && !incomplete;

            logCallback?.Invoke(success
                ? "Process finished successfully!"
                : process.ExitCode != 0
                    ? $"Process exited with code: {process.ExitCode}"
                    : outcome != ConsoleOutputParser.EngineOutcome.None
                        ? $"Process failed (engine reported {outcome}) but exited with code 0."
                        : "Process failed: the engine exited with code 0 but left segments undownloaded.");

            if (success)
                progressCallback?.Report(100);

            var exitCode = success ? 0 : (process.ExitCode != 0 ? process.ExitCode : 1);
            return new EngineRunResult(success, outcome, incomplete, exitCode, forwarder.Live, MuxFailed: !success && forwarder.MuxUnfinished);
        }
        catch (OperationCanceledException)
        {
            logCallback?.Invoke("Process execution was cancelled.");
            return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.None, ExitCode: -1);
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"Process execution error: {ex.Message}");
            return new EngineRunResult(false, ConsoleOutputParser.EngineOutcome.None, ExitCode: -1);
        }
        finally
        {
            SafeKillProcess(process);

            lock (_lockObject)
            {
                if (_currentProcess == process) _currentProcess = null;
                if (_cancellationTokenSource == cts) _cancellationTokenSource = null;
            }

            if (process != null)
            {
                try { process.Dispose(); } catch { }
            }

            try { cts?.Dispose(); } catch { }
        }
    }

    private static void SafeKillProcess(Process? process, bool waitForExit = true)
    {
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: false);
                    }
                    catch { }
                }

                try
                {
                    if (waitForExit) process.WaitForExit(3000);
                }
                catch { }
            }
        }
        catch { }
    }

    internal static void TryCleanupTempDirectory(DownloadOptions options, Action<string>? logCallback)
    {
        try
        {
            var taskDir = SegmentAuditService.ResolveTaskDirForCleanup(options.TmpDir, options.SaveName);
            if (!string.IsNullOrEmpty(taskDir))
            {
                Directory.Delete(taskDir, recursive: true);
                logCallback?.Invoke($"Cleaned temporary task directory: {taskDir}");

                // If taskDir was located in a .nre-tmp folder and that folder is now empty, clean it up too.
                var parent = Path.GetDirectoryName(taskDir);
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(Path.GetFileName(parent), ".nre-tmp", StringComparison.OrdinalIgnoreCase))
                {
                    if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                    {
                        try { Directory.Delete(parent, recursive: false); }
                        catch { }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"Note: Could not clean temporary task directory: {ex.Message}");
        }
    }

    /// <summary>
    /// Backward-compatible static wrapper for unit tests and synchronous callers.
    /// </summary>
    internal static string? TryMergePartialSegments(
        DownloadOptions options,
        Action<string>? logCallback,
        Func<string, string, bool>? mergeRunner = null)
    {
        return new DownloadService().TryMergePartialSegmentsAsync(
            options, logCallback, CancellationToken.None, mergeRunner).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Merges whatever segments the finished (failed) run left in the temp directory
    /// into an output file. Returns the output path, or null when nothing useful is
    /// on disk. The result may contain gaps where segments never arrived.
    /// Tracks the ffmpeg process so cancellation can terminate it safely.
    /// </summary>
    internal async Task<string?> TryMergePartialSegmentsAsync(
        DownloadOptions options,
        Action<string>? logCallback,
        CancellationToken cancellationToken = default,
        Func<string, string, bool>? mergeRunner = null)
    {
        if (cancellationToken.IsCancellationRequested)
            return null;

        var saveDir = string.IsNullOrWhiteSpace(options.SaveDir) ? Environment.CurrentDirectory : options.SaveDir!;
        var taskDir = SegmentAuditService.ResolveTaskDir(options.TmpDir, options.SaveName);
        if (taskDir == null)
        {
            logCallback?.Invoke("No task directory found — cannot merge partial segments.");
            return null;
        }

        var audit = SegmentAuditService.Audit(taskDir);
        if (audit == null || audit.PresentCount == 0)
        {
            logCallback?.Invoke("No downloaded segments found — nothing to merge.");
            return null;
        }

        logCallback?.Invoke(
            $"Segment audit: {audit.PresentCount}/{audit.ManifestCount} segments on disk " +
            $"({audit.MissingIndexes.Count} missing: {SummaryOf(audit.MissingIndexes)}).");
        if (audit.TrackCount > 1)
            logCallback?.Invoke($"Note: {audit.TrackCount} streams were downloaded; only the first track (normally video) is merged; other tracks are not included.");

        var ffmpeg = string.IsNullOrWhiteSpace(options.FFmpegBinaryPath)
            ? FindScriptPath("ffmpeg.exe") ?? "ffmpeg.exe"
            : options.FFmpegBinaryPath!;
        if (mergeRunner == null && !System.IO.File.Exists(ffmpeg))
        {
            logCallback?.Invoke($"ffmpeg not found at '{ffmpeg}' — cannot merge partial segments.");
            return null;
        }

        var saveName = string.IsNullOrWhiteSpace(options.SaveName) ? "partial_" + DateTime.Now.ToString("yyyyMMddHHmmss") : options.SaveName!;
        if (!saveName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            saveName += ".mp4";
        var outputPath = Path.Combine(saveDir, saveName);
        var uniquePath = UniquePath(outputPath);

        var concatList = Path.Combine(Path.GetTempPath(), "nre_partial_" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        if (SegmentMergeService.BuildConcatList(audit.SegmentsDir, concatList) == null)
        {
            logCallback?.Invoke("Failed to build the concat list — cannot merge partial segments.");
            return null;
        }

        logCallback?.Invoke($"Merging {audit.PresentCount} segments into '{uniquePath}' (gaps possible)...");
        try
        {
            if (mergeRunner != null)
            {
                if (!mergeRunner(concatList, uniquePath))
                {
                    logCallback?.Invoke("ffmpeg merge failed — see the engine log for details.");
                    return null;
                }
            }
            else
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ffmpeg,
                    Arguments = $"-hide_banner -loglevel error -y -f concat -safe 0 -i \"{concatList}\" -c copy \"{uniquePath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = false,
                    RedirectStandardError = true
                };

                Process? merge = null;
                lock (_lockObject)
                {
                    if (cancellationToken.IsCancellationRequested)
                        return null;
                    merge = new Process { StartInfo = psi };
                    _currentProcess = merge;
                }

                try
                {
                    if (!merge.Start())
                    {
                        logCallback?.Invoke("Failed to start ffmpeg process.");
                        return null;
                    }

                    var errorTask = merge.StandardError.ReadToEndAsync(cancellationToken);
                    await merge.WaitForExitAsync(cancellationToken);
                    var errorText = await errorTask;

                    if (merge.ExitCode != 0)
                    {
                        var msg = string.IsNullOrWhiteSpace(errorText)
                            ? "ffmpeg merge failed — see the engine log for details."
                            : $"ffmpeg merge failed: {errorText.Trim()}";
                        logCallback?.Invoke(msg);
                        return null;
                    }
                }
                catch (OperationCanceledException)
                {
                    logCallback?.Invoke("ffmpeg merge was cancelled.");
                    return null;
                }
                finally
                {
                    SafeKillProcess(merge);
                    lock (_lockObject)
                    {
                        if (_currentProcess == merge)
                            _currentProcess = null;
                    }
                    merge?.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            logCallback?.Invoke($"ffmpeg merge error: {ex.Message}");
            return null;
        }
        finally
        {
            try { File.Delete(concatList); } catch { }
        }

        logCallback?.Invoke($"Partial merge finished: {uniquePath}");
        return uniquePath;
    }

    internal static string SummaryOf(IReadOnlyList<int> missing)
    {
        if (missing.Count <= 8)
            return string.Join(", ", missing);
        var head = new List<int>();
        for (var i = 0; i < 8; i++)
            head.Add(missing[i]);
        return string.Join(", ", head) + ", …";
    }

    internal static string UniquePath(string path)
    {
        if (!System.IO.File.Exists(path))
            return path;
        var dir = Path.GetDirectoryName(path) ?? ".";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 1; i < 1000; i++)
        {
            var candidate = Path.Combine(dir, $"{stem}_{i}{ext}");
            if (!System.IO.File.Exists(candidate))
                return candidate;
        }
        return path;
    }

    internal static string CreateRetrySaveName(string input, DateTime startedLocal)
    {
        var baseName = "download";
        if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            var candidate = Path.GetFileNameWithoutExtension(uri.AbsolutePath.TrimEnd('/'));
            if (!string.IsNullOrWhiteSpace(candidate))
                baseName = candidate;
        }

        foreach (var invalid in Path.GetInvalidFileNameChars())
            baseName = baseName.Replace(invalid, '_');

        return $"{baseName}_{startedLocal:yyyy-MM-dd_HH-mm-ss}";
    }

    internal static Func<string, string?>? ScriptPathFinder { get; set; }

    internal static string? FindScriptPath(string scriptName)
    {
        if (ScriptPathFinder != null)
            return ScriptPathFinder(scriptName);

        var candidate = Path.Combine(AppContext.BaseDirectory, scriptName);
        if (System.IO.File.Exists(candidate))
            return candidate;
        candidate = Path.Combine(Environment.CurrentDirectory, scriptName);
        return System.IO.File.Exists(candidate) ? candidate : null;
    }

    internal static Func<string?>? PythonExecutableFinder { get; set; }

    /// <summary>
    /// Runs m3u8_cf_bypass.py once through the existing batch wrapper path. Kept
    /// minimal: the CF script manages its own segment reuse via --seg-dir.
    /// </summary>
    internal async Task<bool> TryCfFallbackAsync(
        DownloadOptions options,
        Action<string>? logCallback,
        IProgress<DownloadProgress>? progressCallback,
        CancellationToken cancellationToken,
        Func<ProcessStartInfo, Task<bool>>? customRunner = null)
    {
        customRunner ??= FallbackProcessRunner;

        var scriptPath = FindScriptPath("m3u8_cf_bypass.py");
        if (scriptPath == null)
        {
            logCallback?.Invoke("m3u8_cf_bypass.py not found next to the GUI executable — cannot attempt the CF-bypass fallback.");
            return false;
        }

        var python = PythonExecutableFinder != null
            ? PythonExecutableFinder()
            : await PythonLocator.FindWithCurlCffiAsync(cancellationToken);
        if (python == null && customRunner == null)
        {
            logCallback?.Invoke("No Python with curl_cffi found — cannot attempt the CF-bypass fallback. Install it via: pip install curl_cffi");
            return false;
        }

        var workDir = string.IsNullOrWhiteSpace(options.SaveDir) ? Environment.CurrentDirectory : options.SaveDir;
        var saveName = string.IsNullOrWhiteSpace(options.SaveName) ? "output" : options.SaveName!;
        if (!saveName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            saveName += ".mp4";

        var cfOptions = new CfCommandOptions(
            PythonExe: python ?? "python",
            ScriptPath: scriptPath,
            Url: options.Input!,
            OutputName: saveName,
            WorkDir: workDir,
            SegDir: Path.Combine(AppContext.BaseDirectory, "cf_segments", CfCommandBuilder.ComputeJobId(options.Input, saveName)),
            Referer: CfCommandBuilder.DeriveReferer(options.CfReferer, options.Input ?? string.Empty),
            Cookie: options.CfCookie?.Trim() ?? string.Empty,
            Impersonate: string.IsNullOrWhiteSpace(options.CfImpersonate) ? "chrome" : options.CfImpersonate,
            KeepSegments: options.CfKeepSegments,
            Threads: options.ThreadCount);

        var startInfo = new ProcessStartInfo
        {
            FileName = cfOptions.PythonExe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.Environment["PYTHONUTF8"] = "1";
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add(cfOptions.Url);
        startInfo.ArgumentList.Add("--referer");
        startInfo.ArgumentList.Add(cfOptions.Referer);
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(cfOptions.OutputName);
        startInfo.ArgumentList.Add("--work-dir");
        startInfo.ArgumentList.Add(cfOptions.WorkDir);
        startInfo.ArgumentList.Add("--seg-dir");
        startInfo.ArgumentList.Add(cfOptions.SegDir);
        startInfo.ArgumentList.Add("--impersonate");
        startInfo.ArgumentList.Add(cfOptions.Impersonate);
        startInfo.ArgumentList.Add("--thread-count");
        startInfo.ArgumentList.Add(Math.Clamp(cfOptions.Threads > 0 ? cfOptions.Threads : 12, 1, 64).ToString());
        if (!string.IsNullOrEmpty(cfOptions.Cookie))
        {
            startInfo.ArgumentList.Add("--cookie");
            startInfo.ArgumentList.Add(cfOptions.Cookie);
        }
        if (cfOptions.KeepSegments)
            startInfo.ArgumentList.Add("--keep-segs");

        if (customRunner != null)
            return await customRunner(startInfo);

        var result = await StartTrackedProcessWithOutcomeAsync(
            startInfo, logCallback, progressCallback, cancellationToken);
        return result.Success;
    }

    /// <summary>
    /// Reads a redirected stream in chunks, decodes it and hands the text to the
    /// forwarder. Uses the raw byte stream because BeginOutputReadLine only fires on
    /// LF and N_m3u8DL-RE progress frames contain none.
    /// </summary>
    private static async Task PumpStreamAsync(
        Stream stream, OutputForwarder forwarder, Encoding encoding, CancellationToken token)
    {
        var buffer = new byte[8192];
        // Worst case for one chunk plus a carried partial sequence, so Convert never truncates.
        var decodeBuffer = new char[encoding.GetMaxCharCount(buffer.Length)];
        // Stateful decoder: multibyte ANSI/UTF-8 characters can straddle chunk boundaries.
        var decoder = encoding.GetDecoder();

        while (true)
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                break; // stream closed (process killed)
            }

            if (read <= 0)
                break;

            // Decoder.Convert safely carries partial multibyte sequences across chunks;
            // plain GetChars throws when the output buffer is undersized.
            decoder.Convert(buffer, 0, read, decodeBuffer, 0, decodeBuffer.Length, flush: false,
                out _, out var charCount, out _);

            // A throwing log/progress consumer must not stop the drain: an unread pipe
            // fills (64 KB) and blocks the engine, freezing the status with no error.
            try
            {
                forwarder.AcceptChunk(decodeBuffer, charCount);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Output consumer error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Turns raw engine output into GUI log entries and progress reports. Each pump
    /// chunk is split by <see cref="ConsoleOutputParser.SplitOutput"/>; segment types
    /// drive the behaviour: complete records are emitted to the log immediately,
    /// progress frames are collapsed to at most one snapshot per interval (progress
    /// bar still updates on every change), and an unterminated tail fragment is held
    /// in the pending buffer until the next chunk completes it or the stream ends.
    /// </summary>
    private sealed class OutputForwarder
    {
        private const int ProgressThrottleMs = 500;

        private readonly Action<string>? _logCallback;
        private readonly IProgress<DownloadProgress>? _progressCallback;
        private readonly object _lock = new();
        private readonly StringBuilder _pending = new();
        private bool _pendingIsProgress;
        private DateTime _lastProgressLog = DateTime.MinValue;
        private DateTime _lastMetricsReport = DateTime.MinValue;
        private int _lastReportedPercent = -1;
        private readonly TrackProgressSum _tracks;
        private ConsoleOutputParser.EngineOutcome _outcome = ConsoleOutputParser.EngineOutcome.None;
        private (int Done, int Total)? _lastVideoCount;
        private bool _engineDone;
        private bool _muxStarted;
        private bool _live;
        private bool _streamEncrypted;

        // Repetitive-warning suppression: ffmpeg merge phases can emit thousands of
        // identical "Packet corrupt" lines in seconds, drowning the rest of the log.
        private sealed class SuppressionSlot
        {
            public string? Key;
            public int Count;
        }

        private readonly SuppressionSlot[] _suppressionSlots = new SuppressionSlot[2];
        private DateTime _burstLastEmit = DateTime.MinValue;
        private readonly Action? _onHttpBlocked;

        public OutputForwarder(Action<string>? logCallback, IProgress<DownloadProgress>? progressCallback, TrackProgressSum tracks, Action? onHttpBlocked = null)
        {
            _tracks = tracks;
            _logCallback = logCallback;
            _progressCallback = progressCallback;
            _onHttpBlocked = onHttpBlocked;
        }

        private void EscalateOutcomeLocked(ConsoleOutputParser.EngineOutcome next)
        {
            // The browser-TLS fallback cannot decrypt, so a 403 on an encrypted stream is no
            // reason to abandon the engine: its own segment retries are the only way through.
            if (next == ConsoleOutputParser.EngineOutcome.HttpBlocked && _streamEncrypted)
                next = ConsoleOutputParser.EngineOutcome.FatalError;

            if (next > _outcome)
            {
                _outcome = next;
                if (_outcome == ConsoleOutputParser.EngineOutcome.HttpBlocked)
                    _onHttpBlocked?.Invoke();
            }
        }

        public ConsoleOutputParser.EngineOutcome Outcome
        {
            get { lock (_lock) return _outcome; }
        }

        // A "Done" record outranks the last progress frame, which redirected output may
        // leave one segment short even though the engine merged the whole stream.
        public bool VideoSegmentsIncomplete
        {
            get { lock (_lock) return !_engineDone && _lastVideoCount is { } c && c.Done < c.Total; }
        }

        public bool MuxUnfinished
        {
            get { lock (_lock) return _muxStarted && !_engineDone; }
        }

        public bool Live
        {
            get { lock (_lock) return _live; }
        }

        /// <summary>Accepts decoded characters from a pump chunk. Thread-safe.</summary>
        public void AcceptChunk(char[] chars, int count)
        {
            List<string> toEmit = new();
            lock (_lock)
            {
                _pending.Append(chars, 0, count);
                var text = _pending.ToString();
                _pending.Clear();

                var segments = ConsoleOutputParser.SplitOutput(text, _pendingIsProgress);
                _pendingIsProgress = text.EndsWith('\r');
                for (var i = 0; i < segments.Count; i++)
                {
                    var segment = segments[i];
                    var isLast = i == segments.Count - 1;

                    if (isLast && !segment.IsComplete)
                    {
                        // Unterminated fragment — hold it until the next chunk completes it.
                        _pending.Append(segment.Text);
                        _pendingIsProgress = segment.IsProgress;
                        continue;
                    }

                    if (segment.IsProgress)
                        HandleProgressFrameLocked(segment.Text, toEmit);
                    else
                        EmitRecordLocked(segment.Text, toEmit);
                }
            }

            // Invoked outside the lock so log handlers can re-enter safely.
            Emit(toEmit);
        }

        /// <summary>Callers must hold _lock.</summary>
        private void EmitRecordLocked(string record, List<string> toEmit)
        {
            foreach (var cleaned in ConsoleOutputParser.SplitGluedLogRecords(record))
            {
                var entry = ConsoleOutputParser.Clean(cleaned);
                if (entry.Length > 0)
                {
                    if (ConsoleOutputParser.IsEncryptedStreamRow(entry))
                        _streamEncrypted = true;

                    var outcome = ConsoleOutputParser.ClassifyOutcome(entry);
                    EscalateOutcomeLocked(outcome);

                    if (ConsoleOutputParser.IsEngineDoneRecord(entry))
                        _engineDone = true;

                    if (ConsoleOutputParser.IsMuxStartedRecord(entry))
                        _muxStarted = true;

                    var percent = ConsoleOutputParser.TryExtractRecordPercent(entry);
                    if (percent.HasValue && percent.Value != _lastReportedPercent)
                    {
                        _lastReportedPercent = percent.Value;
                        _progressCallback?.Report(new DownloadProgress(percent.Value));
                    }

                    entry = SuppressRepeatLocked(entry, toEmit);
                    if (entry != null)
                        toEmit.Add(entry);
                }
            }
        }

        private string? SuppressRepeatLocked(string entry, List<string> toEmit)
        {
            var key = ConsoleOutputParser.RepetitionKey(entry);
            if (key == null)
                return entry;

            var now = DateTime.Now;
            var inWindow = (now - _burstLastEmit).TotalMilliseconds < ProgressThrottleMs;

            SuppressionSlot? slot = null;
            foreach (var s in _suppressionSlots)
            {
                if (s != null && string.Equals(s.Key, key, StringComparison.Ordinal))
                {
                    slot = s;
                    break;
                }
            }

            if (slot == null)
            {
                var emptyIndex = Array.FindIndex(_suppressionSlots, s => s == null || s.Count == 0);
                if (emptyIndex < 0)
                {
                    emptyIndex = 0;
                }
                slot = _suppressionSlots[emptyIndex] ??= new SuppressionSlot();
                slot.Key = key;
            }

            if (inWindow)
            {
                slot.Count++;
                _burstLastEmit = now;
                return null;
            }

            FlushSuppressionLocked(toEmit);
            slot.Count = 0;
            _burstLastEmit = now;
            return entry;
        }

        private void FlushSuppressionLocked(List<string> toEmit)
        {
            var total = 0;
            foreach (var s in _suppressionSlots)
            {
                if (s != null)
                {
                    total += s.Count;
                    s.Count = 0;
                }
            }

            if (total > 0)
                toEmit.Add($"… {total} similar messages suppressed.");
        }

        /// <summary>Callers must hold _lock. A percent change is sent at once; size, speed and time left ride along, at most twice a second.</summary>
        private void ReportProgressLocked(int? percent, ConsoleOutputParser.ProgressMetrics? metrics)
        {
            var now = DateTime.Now;
            var percentChanged = percent.HasValue && percent.Value != _lastReportedPercent;
            var metricsDue = metrics.HasValue && (now - _lastMetricsReport).TotalMilliseconds >= ProgressThrottleMs;
            if (!percentChanged && !metricsDue)
                return;

            if (percentChanged)
                _lastReportedPercent = percent!.Value;
            if (metricsDue)
                _lastMetricsReport = now;

            var shown = Math.Max(_lastReportedPercent, 0);
            _progressCallback?.Report(metrics is { } m
                ? new DownloadProgress(shown, m.DownloadedSize, m.TotalSize, m.Speed, m.TimeLeft)
                : new DownloadProgress(shown));
        }

        /// <summary>Callers must hold _lock. Collects throttled progress entries into <paramref name="toEmit"/>.</summary>
        private void HandleProgressFrameLocked(string frame, List<string> toEmit)
        {
            if (ConsoleOutputParser.IsEncryptedStreamRow(frame))
                _streamEncrypted = true;

            var frameOutcome = ConsoleOutputParser.ClassifyOutcome(ConsoleOutputParser.Clean(frame));
            EscalateOutcomeLocked(frameOutcome);

            _live |= ConsoleOutputParser.IsLiveRow(frame);

            var videoCount = ConsoleOutputParser.TryExtractVideoSegmentCount(frame);
            if (videoCount.HasValue)
                _lastVideoCount = videoCount;

            var (percent, metrics) = _tracks.Add(frame);
            ReportProgressLocked(percent, metrics);

            if ((DateTime.Now - _lastProgressLog).TotalMilliseconds < ProgressThrottleMs)
                return;

            _lastProgressLog = DateTime.Now;
            foreach (var row in ConsoleOutputParser.SplitProgressFrame(frame))
            {
                var cleaned = ConsoleOutputParser.RepairFieldSpacing(ConsoleOutputParser.Clean(row));
                if (cleaned.Length > 0)
                    toEmit.Add(cleaned);
            }
        }

        /// <summary>
        /// Emits whatever is still pending after the stream ends: the newest throttled
        /// progress frame and any unterminated tail fragment.
        /// </summary>
        public void FlushPending()
        {
            List<string> lines;
            lock (_lock)
            {
                lines = new List<string>();
                FlushSuppressionLocked(lines);

                if (_pending.Length > 0)
                {
                    var pendingStr = _pending.ToString();
                    var tailOutcome = ConsoleOutputParser.ClassifyOutcome(ConsoleOutputParser.Clean(pendingStr));
                    EscalateOutcomeLocked(tailOutcome);

                    if (ConsoleOutputParser.IsEngineDoneRecord(ConsoleOutputParser.Clean(pendingStr)))
                        _engineDone = true;

                    var tailCount = ConsoleOutputParser.TryExtractVideoSegmentCount(pendingStr);
                    if (tailCount.HasValue)
                        _lastVideoCount = tailCount;

                    var (percent, metrics) = _tracks.Add(pendingStr);
                    ReportProgressLocked(percent, metrics);

                    foreach (var row in ConsoleOutputParser.SplitProgressFrame(pendingStr))
                    {
                        var cleaned = ConsoleOutputParser.RepairFieldSpacing(ConsoleOutputParser.Clean(row));
                        if (cleaned.Length > 0)
                            lines.Add(cleaned);
                    }
                    _pending.Clear();
                }
            }

            Emit(lines);
        }

        private void Emit(List<string> entries)
        {
            foreach (var entry in entries)
                _logCallback?.Invoke(entry);
        }
    }

    public void StopDownload()
    {
        Process? procToKill;
        CancellationTokenSource? ctsToCancel;

        lock (_lockObject)
        {
            procToKill = _currentProcess;
            ctsToCancel = _cancellationTokenSource;
        }

        if (ctsToCancel != null)
        {
            try
            {
                ctsToCancel.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (Exception ex)
            {
                Trace.WriteLine($"Token cancel error: {ex.Message}");
            }
        }

        // No wait: this runs on the UI thread; the run's finally waits for the tree to exit.
        SafeKillProcess(procToKill, waitForExit: false);
    }
}
