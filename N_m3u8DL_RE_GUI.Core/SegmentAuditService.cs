#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace N_m3u8DL_RE_GUI.Core;

/// <summary>
/// Result of comparing an engine temp directory against its manifest.
/// </summary>
public sealed record SegmentAudit(
    string TaskDir,
    string SegmentsDir,
    int ManifestCount,
    int PresentCount,
    IReadOnlyList<int> MissingIndexes,
    int TrackCount = 1)
{
    public bool IsComplete => MissingIndexes.Count == 0 && ManifestCount > 0;
    public double Completeness => ManifestCount == 0 ? 0 : (double)PresentCount / ManifestCount;
}

/// <summary>
/// Audits an N_m3u8DL-RE temp directory (raw.m3u8 + segment files) and reports
/// which manifest segments are missing from disk. Pure file inspection — no
/// network access — so the GUI can show "1268 segments, 4 missing" before a
/// retry or a tolerant merge.
/// </summary>
public static class SegmentAuditService
{
    // Manifest segment lines reference the remote segment path; the ordinal
    // position in the playlist is the segment index the engine stores on disk
    // as <index>.ts / <index:D4>.ts.
    // Engine track folders are "<index>_<group>_<codecs>_<bandwidth>_<language>".
    private static readonly Regex TrackDirPattern = new(@"^(\d+)_", RegexOptions.Compiled);

    private static readonly Regex SegmentLinePattern = new(
        @"^\s*#EXTINF:\s*[\d.]+\s*,", RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>
    /// Locates the task directory N_m3u8DL-RE creates for a run:
    /// "&lt;tmp-dir&gt;/&lt;save-name&gt;". Without an explicit <paramref name="tmpDir"/> the
    /// engine uses its working directory, which is this process's. Returns null when
    /// the name is unknown or the directory is not an engine task directory (no
    /// raw.m3u8); never guesses a sibling. Callers delete the result recursively,
    /// so "." / ".." and plain user folders must not resolve.
    /// </summary>
    private static readonly HashSet<string> EngineArtifactFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "raw.m3u8",
        "meta.json",
        "meta_selected.json"
    };

    public static string? ResolveTaskDir(string? tmpDir, string? saveName)
    {
        if (string.IsNullOrWhiteSpace(saveName))
            return null;

        // The engine replaces characters invalid in file names with '_'.
        var leaf = saveName.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
            leaf = leaf.Replace(invalid, '_');

        // Windows drops trailing dots and spaces from the last segment: "..." or ". ."
        // would name the Temp Dir itself.
        if (leaf.TrimEnd('.', ' ').Length == 0)
            return null;

        var root = string.IsNullOrWhiteSpace(tmpDir) ? Environment.CurrentDirectory : tmpDir.Trim();
        var task = Path.Combine(root, leaf);
        return File.Exists(Path.Combine(task, "raw.m3u8")) ? task : null;
    }

    /// <summary>
    /// Locates the task directory for cleanup after an engine run completes.
    /// Unlike <see cref="ResolveTaskDir"/> (which strictly requires raw.m3u8 for audit/partial merge),
    /// this also matches when N_m3u8DL-RE's own --del-after-done has already deleted raw.m3u8,
    /// leaving engine metadata, track subdirectories (e.g. "0__..."), or an isolated temp folder behind.
    /// Returns null if the directory does not exist or contains non-engine user content.
    /// </summary>
    public static string? ResolveTaskDirForCleanup(string? tmpDir, string? saveName)
    {
        if (string.IsNullOrWhiteSpace(saveName))
            return null;

        var leaf = saveName.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
            leaf = leaf.Replace(invalid, '_');

        // Windows drops trailing dots and spaces from the last segment: "..." or ". ."
        // would name the Temp Dir itself.
        if (leaf.TrimEnd('.', ' ').Length == 0)
            return null;

        var root = string.IsNullOrWhiteSpace(tmpDir) ? Environment.CurrentDirectory : tmpDir.Trim();
        var task = Path.Combine(root, leaf);
        if (!Directory.Exists(task))
            return null;

        // 1. Direct match: manifest still exists (e.g. CLI ran with --del-after-done false)
        if (File.Exists(Path.Combine(task, "raw.m3u8")))
            return task;

        // 2. Direct match: engine metadata exists
        if (File.Exists(Path.Combine(task, "meta.json")) ||
            File.Exists(Path.Combine(task, "meta_selected.json")))
            return task;

        // 3. Structural match: contains track subdirectories matching TrackDirPattern (^(\d+)_)
        // and only engine artifact files (if any) in the task directory.
        var subDirs = Directory.GetDirectories(task);
        if (subDirs.Length > 0 && subDirs.All(d => TrackDirPattern.IsMatch(Path.GetFileName(d))))
        {
            var files = Directory.GetFiles(task);
            if (files.All(f => EngineArtifactFileNames.Contains(Path.GetFileName(f))))
            {
                return task;
            }
        }

        // 4. Isolated temp folder (.nre-tmp): dedicated app temp folder
        if (root.EndsWith(".nre-tmp", StringComparison.OrdinalIgnoreCase) ||
            root.Contains(".nre-tmp" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            root.Contains(".nre-tmp" + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            var files = Directory.GetFiles(task);
            if (files.All(f => EngineArtifactFileNames.Contains(Path.GetFileName(f))))
            {
                return task;
            }
        }

        return null;
    }

    /// <summary>
    /// Audits a task directory. The engine stores the playlist at
    /// &lt;task&gt;/raw.m3u8 and one "&lt;index&gt;_..." subdirectory per selected stream
    /// (e.g. "0____"); the lowest index is audited and the rest only counted.
    /// </summary>
    public static SegmentAudit? Audit(string taskDir)
    {
        if (string.IsNullOrWhiteSpace(taskDir) || !Directory.Exists(taskDir))
            return null;

        var manifestPath = Path.Combine(taskDir, "raw.m3u8");
        if (!File.Exists(manifestPath))
            return null;

        var trackDirs = Directory.GetDirectories(taskDir)
            .Select(d => (Dir: d, Index: TrackDirPattern.Match(Path.GetFileName(d))))
            .Where(t => t.Index.Success)
            .OrderBy(t => long.TryParse(t.Index.Groups[1].Value, out var n) ? n : long.MaxValue)
            .Select(t => t.Dir)
            .ToList();
        var segmentsDir = trackDirs.Count > 0 ? trackDirs[0] : null;

        var manifestCount = SegmentLinePattern.Matches(File.ReadAllText(manifestPath)).Count;
        if (manifestCount == 0)
            return new SegmentAudit(taskDir, segmentsDir ?? string.Empty, 0, 0, Array.Empty<int>());

        var present = new HashSet<int>();
        if (segmentsDir != null)
        {
            foreach (var file in Directory.EnumerateFiles(segmentsDir, "*.ts"))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (int.TryParse(stem, out var index))
                    present.Add(index);
            }
        }

        var missing = new List<int>();
        for (var i = 0; i < manifestCount; i++)
        {
            if (!present.Contains(i))
                missing.Add(i);
        }

        return new SegmentAudit(
            taskDir,
            segmentsDir ?? string.Empty,
            manifestCount,
            manifestCount - missing.Count,
            missing,
            Math.Max(1, trackDirs.Count));
    }
}

/// <summary>
/// Builds an ffmpeg concat list from a segment directory, tolerating missing
/// segment files, and exposes the merge command for the GUI to run.
/// </summary>
public static class SegmentMergeService
{
    /// <summary>
    /// Writes an ffmpeg concat demuxer list for every "*.ts" in
    /// <paramref name="segmentsDir"/> (ordinal order) and returns its path, or null
    /// when no segments exist.
    /// </summary>
    public static string? BuildConcatList(string segmentsDir, string outputPath)
    {
        if (string.IsNullOrWhiteSpace(segmentsDir) || !Directory.Exists(segmentsDir))
            return null;

        var files = Directory.GetFiles(segmentsDir, "*.ts");
        if (files.Length == 0)
            return null;

        Array.Sort(files, (a, b) =>
        {
            var stemA = Path.GetFileNameWithoutExtension(a);
            var stemB = Path.GetFileNameWithoutExtension(b);
            if (int.TryParse(stemA, out var intA) && int.TryParse(stemB, out var intB))
                return intA.CompareTo(intB);
            return string.CompareOrdinal(a, b);
        });

        using var writer = new StreamWriter(outputPath, append: false, new System.Text.UTF8Encoding(false));
        foreach (var file in files)
        {
            var normalized = file.Replace('\\', '/');
            writer.Write("file '");
            writer.Write(normalized.Replace("'", @"'\''"));
            writer.WriteLine('\'');
        }

        return outputPath;
    }
}
