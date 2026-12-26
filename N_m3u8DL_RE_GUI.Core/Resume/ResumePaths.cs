#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace N_m3u8DL_RE_GUI.Core.Resume;

public static class ResumePaths
{
    private const string TmpSubfolder = ".nre-tmp";
    private const int MaxCleanLength = 50;

    private static readonly string[] ReservedDeviceNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM0",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT0"
    };

    /// <summary>
    /// Resolves the temp directory to use for a download according to precedence:
    /// 1. User manual override (userOverride) if non-empty
    /// 2. Active resumed job directory (resumeJobDir) if non-empty AND resumeJobSaveName matches saveName
    /// 3. Deterministically derived directory from saveDir and saveName
    /// </summary>
    public static string ResolveTmpDir(
        string? userOverride,
        string? resumeJobDir,
        string? resumeJobSaveName,
        string? saveDir,
        string? saveName,
        string? url = null)
    {
        if (!string.IsNullOrWhiteSpace(userOverride))
        {
            return userOverride.Trim();
        }

        // The save name is the key the whole feature is built on: it derives the
        // directory, names the record, and labels the banner. A resumed job's
        // folder therefore applies only while the name still points at that job.
        // Without this, abandoning a failed resume leaves the old folder steering
        // the next download, and del-after-done then destroys the old partial.
        if (!string.IsNullOrWhiteSpace(resumeJobDir) &&
            !string.IsNullOrWhiteSpace(resumeJobSaveName) &&
            !string.IsNullOrWhiteSpace(saveName) &&
            string.Equals(resumeJobSaveName.Trim(), saveName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return resumeJobDir.Trim();
        }

        var defaultTmp = DeriveTmpDir(saveDir, saveName);
        if (string.IsNullOrWhiteSpace(defaultTmp))
        {
            return string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(url))
        {
            var jobId = CfCommandBuilder.ComputeJobId(url, saveName ?? string.Empty);
            return Path.Combine(defaultTmp, jobId);
        }

        return defaultTmp;
    }

    /// <summary>
    /// True when <paramref name="tmpDir"/> is a folder this app derived for exactly one
    /// download, so deleting it whole cannot touch anything else: a directory below the
    /// <c>.nre-tmp</c> folder, or one named after the job id. A user-supplied Temp Dir is
    /// returned verbatim by <see cref="ResolveTmpDir"/> and may be shared by several jobs
    /// or hold the user's own files, so it is not owned.
    /// </summary>
    public static bool IsJobOwnedTmpDir(string? tmpDir, string? jobId)
    {
        if (string.IsNullOrWhiteSpace(tmpDir))
        {
            return false;
        }

        var segments = tmpDir.Trim().Split(new[] { '\\', '/' },StringSplitOptions.RemoveEmptyEntries);
        var last = segments.Length - 1;
        for (var i = 0; i < last; i++)
        {
            if (string.Equals(segments[i], TmpSubfolder, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return !string.IsNullOrWhiteSpace(jobId) &&
               last >= 0 &&
               string.Equals(segments[last], jobId.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Derives a deterministic, predictable temporary directory under the save directory
    /// based on the save name. Returns empty string if saveDir is not specified.
    /// </summary>
    public static string DeriveTmpDir(string? saveDir, string? saveName)
    {
        if (string.IsNullOrWhiteSpace(saveDir))
        {
            return string.Empty;
        }

        var leaf = SanitizeSaveName(saveName);
        return Path.Combine(saveDir.Trim(), TmpSubfolder, leaf);
    }

    private static string SanitizeSaveName(string? rawName)
    {
        var input = rawName?.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            return "download";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(input.Length);

        foreach (var ch in input)
        {
            if (ch < 32 || Array.IndexOf(invalidChars, ch) >= 0)
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(ch);
            }
        }

        var clean = sb.ToString().Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(clean))
        {
            clean = "download";
        }

        // Check for reserved Windows device names (e.g. CON, PRN, AUX, NUL, COM1, etc.)
        var stem = Path.GetFileNameWithoutExtension(clean);
        foreach (var reserved in ReservedDeviceNames)
        {
            if (string.Equals(stem, reserved, StringComparison.OrdinalIgnoreCase))
            {
                clean = "_" + clean;
                break;
            }
        }

        // If the name is long, bound it and append a short hash of the full original name
        // to avoid prefix collisions.
        if (clean.Length > MaxCleanLength || input.Length > MaxCleanLength)
        {
            var hash = ComputeShortHash(input);
            var prefix = clean.Length > MaxCleanLength ? clean.Substring(0, MaxCleanLength).TrimEnd('.', ' ', '_') : clean;
            clean = $"{prefix}_{hash}";
        }

        return clean;
    }

    private static string ComputeShortHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        // Take first 6 bytes (12 hex chars) for a compact unique signature
        return Convert.ToHexString(bytes, 0, 6).ToLowerInvariant();
    }
}
