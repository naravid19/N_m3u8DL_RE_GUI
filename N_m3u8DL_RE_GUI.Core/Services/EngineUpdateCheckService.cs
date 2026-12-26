#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace N_m3u8DL_RE_GUI.Core.Services;

public sealed record EngineVersionResult(Version? Local, UpdateCheckResult? Remote);

public sealed class EngineUpdateCheckService
{
    private const string UpstreamOwner = "nilaoda";
    private const string UpstreamRepo = "N_m3u8DL-RE";

    private static readonly Regex VersionPattern = new(@"(?<!\.)\b(\d+\.\d+\.\d+)(?!\.)", RegexOptions.Compiled);
    private static readonly TimeSpan DefaultProbeTimeout = TimeSpan.FromSeconds(5);

    private readonly IUpdateCheckService _updateCheck;
    private readonly string _engineExePath;
    private readonly TimeSpan _probeTimeout;

    public EngineUpdateCheckService(IUpdateCheckService updateCheck, string engineExePath, TimeSpan? probeTimeout = null)
    {
        _updateCheck = updateCheck ?? throw new ArgumentNullException(nameof(updateCheck));
        _engineExePath = engineExePath ?? throw new ArgumentNullException(nameof(engineExePath));
        _probeTimeout = probeTimeout ?? DefaultProbeTimeout;
    }

    public async Task<EngineVersionResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var local = await ProbeLocalVersionAsync(cancellationToken).ConfigureAwait(false);
        if (local is null)
            return new EngineVersionResult(null, null);

        // shortcut: "-beta" suffix is ignored by System.Version; a stable 0.6.0 release will not be flagged as newer than 0.6.0-beta.
        var remote = await _updateCheck.CheckForUpdateAsync(UpstreamOwner, UpstreamRepo, local).ConfigureAwait(false);
        return new EngineVersionResult(local, remote);
    }

    private async Task<Version?> ProbeLocalVersionAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_engineExePath) || !File.Exists(_engineExePath))
            return null;

        var psi = new ProcessStartInfo(_engineExePath, "--version")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        Process? process = null;
        try
        {
            process = Process.Start(psi);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[EngineUpdateCheck] Process.Start failed: {ex.Message}");
            return null;
        }

        if (process is null)
            return null;

        using (process)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_probeTimeout);

            var outTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var errTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                await Task.WhenAll(outTask, errTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                SafeKillProcess(process);

                if (cancellationToken.IsCancellationRequested)
                    throw;

                Trace.WriteLine($"[EngineUpdateCheck] Probe timed out after {_probeTimeout.TotalSeconds}s");
                return null;
            }
            catch (Exception ex)
            {
                SafeKillProcess(process);
                Trace.WriteLine($"[EngineUpdateCheck] Probe execution failed: {ex.Message}");
                return null;
            }

            if (process.ExitCode != 0)
            {
                Trace.WriteLine($"[EngineUpdateCheck] Probe process exited with non-zero code {process.ExitCode}");
                return null;
            }

            var stdout = outTask.Result;
            var stderr = errTask.Result;

            var match = VersionPattern.Match(stdout);
            if (!match.Success)
                match = VersionPattern.Match(stderr);

            if (match.Success && Version.TryParse(match.Groups[1].Value, out var parsedVersion))
                return parsedVersion;

            Trace.WriteLine($"[EngineUpdateCheck] No version found in probe output. stdout: '{stdout.Trim()}', stderr: '{stderr.Trim()}'");
            return null;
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
                catch (Exception ex)
                {
                    Trace.WriteLine($"[EngineUpdateCheck] Process tree kill failed: {ex.Message}; falling back to root process kill");
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: false);
                    }
                    catch (Exception rootEx)
                    {
                        Trace.WriteLine($"[EngineUpdateCheck] Root process kill failed: {rootEx.Message}");
                    }
                }

                try
                {
                    if (waitForExit) process.WaitForExit(3000);
                }
                catch (Exception waitEx)
                {
                    Trace.WriteLine($"[EngineUpdateCheck] WaitForExit failed: {waitEx.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[EngineUpdateCheck] SafeKillProcess failed: {ex.Message}");
        }
    }
}
