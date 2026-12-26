#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using N_m3u8DL_RE_GUI.Core;
using N_m3u8DL_RE_GUI.Core.Resume;

namespace N_m3u8DL_RE_GUI.Services;

/// <summary>
/// Persists and manages download job resume records keyed by job ID under %LOCALAPPDATA%\N_m3u8DL_RE_GUI\jobs\&lt;jobId&gt;.json.
/// Allows recovering interrupted downloads by attaching a fresh link to existing temp segments.
/// Migrates legacy active-job.json to the new jobs directory on first access.
/// </summary>
public class ResumeJobStore
{
    private static readonly Lazy<ResumeJobStore> _default = new(() => new ResumeJobStore());
    public static ResumeJobStore Default => _default.Value;

    private readonly string _jobsDir;
    private readonly string _legacyRecordFilePath;
    private readonly object _lock = new();
    private string? _lastJobId;

    public string JobsDirectory => _jobsDir;
    public string RecordFilePath => _legacyRecordFilePath;

    public ResumeJobStore(string? baseDirOrRecordPath = null)
    {
        if (baseDirOrRecordPath != null && baseDirOrRecordPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            _legacyRecordFilePath = baseDirOrRecordPath;
            var parent = Path.GetDirectoryName(baseDirOrRecordPath) ?? ".";
            _jobsDir = Path.Combine(parent, "jobs");
        }
        else
        {
            var baseDir = baseDirOrRecordPath ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "N_m3u8DL_RE_GUI");
            _jobsDir = Path.Combine(baseDir, "jobs");
            _legacyRecordFilePath = Path.Combine(baseDir, "active-job.json");
        }
    }

    public string GetJobFilePath(string jobId) => Path.Combine(_jobsDir, $"{jobId}.json");

    /// <summary>
    /// Writes a new active job record keyed by jobId.
    /// Note: Only the hostname is extracted from the URL; credentials/tokens are never persisted.
    /// </summary>
    public ResumeJob? Begin(string? urlOrHost, string saveName, string saveDir, string tmpDir, string? jobId = null)
    {
        lock (_lock)
        {
            try
            {
                var host = ExtractHost(urlOrHost);
                var resolvedJobId = string.IsNullOrWhiteSpace(jobId)
                    ? CfCommandBuilder.ComputeJobId(urlOrHost, saveName)
                    : jobId;

                _lastJobId = resolvedJobId;

                var job = new ResumeJob(
                    SaveName: saveName?.Trim() ?? string.Empty,
                    SaveDir: saveDir?.Trim() ?? string.Empty,
                    TmpDir: tmpDir?.Trim() ?? string.Empty,
                    SourceHost: host,
                    StartedAt: DateTimeOffset.UtcNow,
                    JobId: resolvedJobId
                );

                if (!Directory.Exists(_jobsDir))
                {
                    Directory.CreateDirectory(_jobsDir);
                }

                var jobPath = GetJobFilePath(resolvedJobId);
                var json = JsonSerializer.Serialize(job, new JsonSerializerOptions { WriteIndented = true });
                AtomicFile.WriteAllText(jobPath, json);

                return job;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ResumeJobStore] Failed to begin job: {ex}");
                return null;
            }
        }
    }

    /// <summary>
    /// Removes the active job record upon successful completion of the download.
    /// If jobId is omitted, completes the most recent job or all jobs.
    /// </summary>
    public void Complete(string? jobId = null)
    {
        lock (_lock)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(jobId))
                {
                    var jobPath = GetJobFilePath(jobId);
                    if (File.Exists(jobPath))
                    {
                        File.Delete(jobPath);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(_lastJobId))
                {
                    var jobPath = GetJobFilePath(_lastJobId);
                    if (File.Exists(jobPath))
                    {
                        File.Delete(jobPath);
                    }
                }
                else if (Directory.Exists(_jobsDir))
                {
                    foreach (var file in Directory.EnumerateFiles(_jobsDir, "*.json"))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }

                if (File.Exists(_legacyRecordFilePath))
                {
                    try { File.Delete(_legacyRecordFilePath); } catch { }
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ResumeJobStore] Failed to complete job record: {ex}");
            }
        }
    }

    /// <summary>
    /// Migrates active-job.json into jobs/<jobId>.json if it exists.
    /// Migrates by copy, deleting the old file only after the new one is written and read back.
    /// </summary>
    public void MigrateLegacyIfNeeded()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_legacyRecordFilePath))
                    return;

                var json = File.ReadAllText(_legacyRecordFilePath);
                var job = JsonSerializer.Deserialize<ResumeJob>(json);
                if (job == null)
                {
                    File.Delete(_legacyRecordFilePath);
                    return;
                }

                var jobId = job.JobId ?? CfCommandBuilder.ComputeJobId(job.SourceHost, job.SaveName);
                if (!Directory.Exists(_jobsDir))
                {
                    Directory.CreateDirectory(_jobsDir);
                }

                var targetPath = GetJobFilePath(jobId);
                AtomicFile.WriteAllText(targetPath, json);

                if (File.Exists(targetPath) && File.ReadAllText(targetPath) == json)
                {
                    File.Delete(_legacyRecordFilePath);
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ResumeJobStore] Migration error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Checks for an existing interrupted job that has recoverable bytes on disk.
    /// Returns null if no record exists, if the record is corrupt, if the temp folder is missing,
    /// or if the temp folder is empty (in which case the stale record is also cleaned up).
    /// </summary>
    public ResumeJob? TryFindResumable(string? jobId = null)
    {
        lock (_lock)
        {
            try
            {
                MigrateLegacyIfNeeded();

                if (!string.IsNullOrWhiteSpace(jobId))
                {
                    return InspectJobFile(GetJobFilePath(jobId));
                }

                if (!Directory.Exists(_jobsDir))
                {
                    return null;
                }

                foreach (var file in Directory.EnumerateFiles(_jobsDir, "*.json"))
                {
                    var found = InspectJobFile(file);
                    if (found != null)
                        return found;
                }

                return null;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ResumeJobStore] TryFindResumable error: {ex.Message}");
                return null;
            }
        }
    }

    private ResumeJob? InspectJobFile(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            var json = File.ReadAllText(filePath);
            var job = JsonSerializer.Deserialize<ResumeJob>(json);
            if (job == null || string.IsNullOrWhiteSpace(job.TmpDir))
            {
                return null;
            }

            var ownedDir = ResolveOwnedDir(job);
            if (ownedDir == null || !Directory.Exists(ownedDir))
            {
                return null;
            }

            long totalBytes = 0;
            var dirInfo = new DirectoryInfo(ownedDir);
            foreach (var file in dirInfo.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                totalBytes += file.Length;
            }

            if (totalBytes <= 0)
            {
                // No segments landed before the download stopped; clean up the stale record
                try { File.Delete(filePath); } catch { }
                return null;
            }

            var id = job.JobId ?? Path.GetFileNameWithoutExtension(filePath);
            return job with { ExistingBytes = totalBytes, JobId = id };
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[ResumeJobStore] InspectJobFile error for {filePath}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Discards the interrupted download by deleting the temporary directory files
    /// and removing the job record.
    /// Returns false if deleting the temp directory fails (e.g. due to file locks),
    /// keeping the record intact.
    /// </summary>
    public bool Discard(string? jobId = null)
    {
        lock (_lock)
        {
            try
            {
                MigrateLegacyIfNeeded();

                if (!string.IsNullOrWhiteSpace(jobId))
                {
                    return DiscardJobFile(GetJobFilePath(jobId));
                }

                if (!Directory.Exists(_jobsDir))
                    return true;

                bool allOk = true;
                var files = Directory.GetFiles(_jobsDir, "*.json");
                if (files.Length == 0) return true;

                foreach (var file in files)
                {
                    if (!DiscardJobFile(file))
                        allOk = false;
                }
                return allOk;
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"[ResumeJobStore] Failed to discard job: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// The folder <see cref="Discard"/> will delete for this job, or null when there is none
    /// on disk. Shown in the Discard dialog so the user sees exactly what goes.
    /// </summary>
    public static string? GetOwnedTaskDirectory(ResumeJob? job)
    {
        var dir = job == null ? null : ResolveOwnedDir(job);
        return dir != null && Directory.Exists(dir) ? dir : null;
    }

    /// <summary>
    /// The folder that belongs to this job alone. A derived temp dir is the job's own;
    /// for a user-supplied (possibly shared) Temp Dir only the engine's task directory
    /// inside it is, and never the Temp Dir itself.
    /// </summary>
    private static string? ResolveOwnedDir(ResumeJob job)
    {
        if (string.IsNullOrWhiteSpace(job.TmpDir))
        {
            return null;
        }

        return ResumePaths.IsJobOwnedTmpDir(job.TmpDir, job.JobId)
            ? job.TmpDir
            : SegmentAuditService.ResolveTaskDirForCleanup(job.TmpDir, job.SaveName);
    }

    private bool DiscardJobFile(string filePath)
    {
        if (!File.Exists(filePath))
            return true;

        try
        {
            var json = File.ReadAllText(filePath);
            var job = JsonSerializer.Deserialize<ResumeJob>(json);

            var ownedDir = job == null ? null : ResolveOwnedDir(job);
            if (ownedDir != null && Directory.Exists(ownedDir))
            {
                try
                {
                    Directory.Delete(ownedDir, recursive: true);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[ResumeJobStore] Failed to delete tmp directory: {ex.Message}");
                    return false;
                }
            }

            File.Delete(filePath);
            return true;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[ResumeJobStore] DiscardJobFile error: {ex.Message}");
            return false;
        }
    }

    private static string ExtractHost(string? urlOrHost)
    {
        if (string.IsNullOrWhiteSpace(urlOrHost))
        {
            return string.Empty;
        }

        var trimmed = urlOrHost.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return uri.Host;
        }

        var clean = trimmed;
        var queryIdx = clean.IndexOf('?');
        if (queryIdx >= 0) clean = clean[..queryIdx];

        var slashIdx = clean.IndexOf('/');
        if (slashIdx >= 0) clean = clean[..slashIdx];

        return clean;
    }
}
