#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using N_m3u8DL_RE_GUI.Core.Entities;

namespace N_m3u8DL_RE_GUI.Core.Services;

public sealed class EngineDoctorService
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(40);

    private readonly string _engineExePath;
    private readonly TimeSpan _timeout;

    public EngineDoctorService(string engineExePath, TimeSpan? timeout = null)
    {
        _engineExePath = engineExePath ?? throw new ArgumentNullException(nameof(engineExePath));
        _timeout = timeout ?? DefaultTimeout;
    }

    public async Task<EngineDoctorResult> RunAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_engineExePath) || !File.Exists(_engineExePath))
            return new EngineDoctorResult(EngineDoctorStatus.Unsupported, null, "Executable not found");

        var psi = new ProcessStartInfo(_engineExePath, "doctor --json")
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
            Trace.WriteLine($"[EngineDoctorService] Process.Start failed: {ex.Message}");
            return new EngineDoctorResult(EngineDoctorStatus.Unsupported, null, ex.Message);
        }

        if (process is null)
            return new EngineDoctorResult(EngineDoctorStatus.Unsupported, null, "Failed to start process");

        using (process)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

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

                Trace.WriteLine($"[EngineDoctorService] Execution timed out after {_timeout.TotalSeconds}s");
                return new EngineDoctorResult(EngineDoctorStatus.Timeout, null, "Doctor command timed out");
            }
            catch (Exception ex)
            {
                SafeKillProcess(process);
                Trace.WriteLine($"[EngineDoctorService] Execution failed: {ex.Message}");
                return new EngineDoctorResult(EngineDoctorStatus.Failed, null, ex.Message);
            }

            var stdout = await outTask.ConfigureAwait(false);
            var report = EngineDoctorParser.Parse(stdout);
            if (report is not null)
            {
                return new EngineDoctorResult(EngineDoctorStatus.Success, report);
            }

            return new EngineDoctorResult(EngineDoctorStatus.Unsupported, null, "Doctor command is unsupported or returned invalid output");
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
                    Trace.WriteLine($"[EngineDoctorService] Process tree kill failed: {ex.Message}; falling back to root process kill");
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: false);
                    }
                    catch (Exception rootEx)
                    {
                        Trace.WriteLine($"[EngineDoctorService] Root process kill failed: {rootEx.Message}");
                    }
                }

                try
                {
                    if (waitForExit) process.WaitForExit(3000);
                }
                catch (Exception waitEx)
                {
                    Trace.WriteLine($"[EngineDoctorService] WaitForExit failed: {waitEx.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[EngineDoctorService] SafeKillProcess failed: {ex.Message}");
        }
    }
}
