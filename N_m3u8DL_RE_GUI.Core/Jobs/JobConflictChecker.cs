#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace N_m3u8DL_RE_GUI.Core.Jobs;

public static class JobConflictChecker
{
    /// <summary>
    /// Checks whether an active (Queued, Running, or Stopping) job conflicts with the given save/tmp targets.
    /// An empty save name never matches.
    /// </summary>
    public static DownloadJob? FindConflict(
        IEnumerable<DownloadJob> jobs,
        string? saveDir,
        string? saveName,
        string? tmpDir)
    {
        if (string.IsNullOrWhiteSpace(saveName))
            return null;

        var cleanSaveName = saveName.Trim();
        string? candidateSavePath = null;
        if (!string.IsNullOrWhiteSpace(saveDir))
        {
            try
            {
                candidateSavePath = Path.GetFullPath(Path.Combine(saveDir, cleanSaveName));
            }
            catch
            {
                candidateSavePath = null;
            }
        }

        string? candidateTmpPath = null;
        if (!string.IsNullOrWhiteSpace(tmpDir))
        {
            try
            {
                candidateTmpPath = Path.GetFullPath(Path.Combine(tmpDir, cleanSaveName));
            }
            catch
            {
                candidateTmpPath = null;
            }
        }

        foreach (var job in jobs)
        {
            if (job.State != JobState.Queued &&
                job.State != JobState.Running &&
                job.State != JobState.Stopping)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(job.SaveName))
                continue;

            var jobSaveName = job.SaveName.Trim();

            // Check SaveDir + SaveName collision
            if (candidateSavePath != null && !string.IsNullOrWhiteSpace(job.SaveDir))
            {
                try
                {
                    var jobSavePath = Path.GetFullPath(Path.Combine(job.SaveDir, jobSaveName));
                    if (string.Equals(candidateSavePath, jobSavePath, StringComparison.OrdinalIgnoreCase))
                        return job;
                }
                catch { }
            }

            // Check TmpDir + SaveName collision
            if (candidateTmpPath != null && !string.IsNullOrWhiteSpace(job.TmpDir))
            {
                try
                {
                    var jobTmpPath = Path.GetFullPath(Path.Combine(job.TmpDir, jobSaveName));
                    if (string.Equals(candidateTmpPath, jobTmpPath, StringComparison.OrdinalIgnoreCase))
                        return job;
                }
                catch { }
            }
        }

        return null;
    }

    /// <summary>
    /// The first of "name", "name (2)", "name (3)"... that no active job uses, as is or with
    /// ".mp4" (the name Cloudflare and Abyss runs save under). For a browser-capture start,
    /// which has nobody to answer a "name already in use" dialog.
    /// </summary>
    public static string FreeSaveName(
        IReadOnlyCollection<DownloadJob> jobs,
        string? saveDir,
        string saveName,
        Func<string, string?> tmpDirFor)
    {
        bool Taken(string name) =>
            FindConflict(jobs, saveDir, name, tmpDirFor(name)) != null ||
            FindConflict(jobs, saveDir, name + ".mp4", null) != null;

        if (string.IsNullOrWhiteSpace(saveName) || !Taken(saveName))
            return saveName;

        for (var n = 2; ; n++)
        {
            var candidate = $"{saveName} ({n})";
            if (!Taken(candidate))
                return candidate;
        }
    }
}
